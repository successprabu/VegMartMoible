using Microsoft.EntityFrameworkCore;
using VegMarket.Application;
using VegMarket.Domain;
using VegMarket.Persistence;

namespace VegMarket.Api;

/// <summary>Collections from customers, payments to suppliers and customer and supplier account statements.</summary>
internal static partial class TradeEndpoints
{
    private static void MapSettlements(RouteGroupBuilder api, RouteGroupBuilder branch)
    {
        api.MapGet("/parties/{id:guid}/statement", Statement).RequireAuthorization().WithTags("Customers and suppliers");
        branch.MapPost("/settlements", PostSettlement).WithTags("Collections and payments");
        branch.MapGet("/settlements", ListSettlements).WithTags("Collections and payments");
        branch.MapGet("/settlements/{id:guid}", GetSettlement).WithTags("Collections and payments");
    }

    private sealed record LedgerRow(DocumentKind Kind, Guid Id, Guid BranchId, int Number, DateOnly BusinessDate,
        DateTimeOffset CreatedAt, decimal Total, decimal Change);

    private sealed record OpenBill(Guid Id, int Number, DateTimeOffset CreatedAt, decimal Owed);

    private static async Task<IResult> PostSettlement(Guid branchId, PostSettlement input, PostSettlementValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        if (await Replay(db.Settlements, actor, branchId, input.ClientRequestId, ct) is { } replayed)
            return replayed == Guid.Empty ? Duplicate() : Results.Ok(await SettlementDocumentOf(db, actor, replayed, ct));

        var party = await db.Parties.AsNoTracking()
            .SingleOrDefaultAsync(p => p.OrganizationId == actor.OrganizationId && p.Id == input.PartyId, ct);
        if (party is null)
            return Invalid("partyId", "The selected customer or supplier is unavailable.");

        var now = clock.GetUtcNow();
        var date = await BusinessDate(db, actor, now, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // One settlement per party at a time, and its credit bills locked so a return cannot take the same balance.
        await db.Database.ExecuteSqlAsync($"""
            SELECT 1 FROM "Parties" WHERE "OrganizationId" = {actor.OrganizationId} AND "Id" = {party.Id} FOR UPDATE
            """, ct);
        var open = await OpenBills(db, actor, party, true, ct);
        if (input.BillId is { } first)
        {
            if (!open.Any(b => b.Id == first))
                return Invalid("billId", "Nothing is owed on that bill.");
            open = open.OrderBy(b => b.Id == first ? 0 : 1).ToList();
        }
        var amount = input.Payments.Sum(p => p.Amount);
        var owed = open.Sum(b => b.Owed);
        if (amount > owed)
            return Invalid("payments", owed > 0
                ? $"Only {owed:0.00} is owed. Enter at most that amount."
                : "Nothing is owed right now.");

        var kind = party.Kind == PartyKind.Customer ? DocumentKind.Collection : DocumentKind.SupplierPayment;
        var number = await NextNumber(db, actor, branchId, kind, ct);
        var customer = party.Kind == PartyKind.Customer;
        var settlement = new Settlement
        {
            OrganizationId = actor.OrganizationId, BranchId = branchId, Kind = party.Kind, Number = number,
            ClientRequestId = input.ClientRequestId, PartyId = party.Id, BusinessDate = date, Amount = amount,
            Note = Optional(input.Note), CreatedBy = actor.Id, CreatedAt = now,
            Payments = input.Payments.Select(p => new SettlementPayment { Mode = p.Mode, Amount = p.Amount }).ToList(),
        };
        foreach (var (billId, share) in SettlementMath.Allocate(amount, open.Select(b => (b.Id, b.Owed))))
            settlement.Allocations.Add(new SettlementAllocation
            {
                OrganizationId = actor.OrganizationId, SaleId = customer ? billId : null,
                PurchaseId = customer ? null : billId, Amount = share
            });
        db.Settlements.Add(settlement);
        BusinessEndpoints.Audit(db, actor, settlement.Id, customer ? "collection.posted" : "supplier-payment.posted", now);
        if (await SaveOrReplay(db, ct))
            return await AfterRace(db.Settlements, db, actor, branchId, input.ClientRequestId, SettlementDocumentOf, ct);
        await transaction.CommitAsync(ct);
        return Results.Json(await SettlementDocumentOf(db, actor, settlement.Id, ct), statusCode: 201);
    }

    /// <summary>The party's bills with something still owed, oldest first. With lockRows, locks them for this transaction.</summary>
    private static async Task<List<OpenBill>> OpenBills(MarketDb db, Actor actor, Party party, bool lockRows,
        CancellationToken ct)
    {
        var org = actor.OrganizationId;
        if (party.Kind == PartyKind.Customer)
        {
            if (lockRows)
                await db.Database.ExecuteSqlAsync($"""
                    SELECT 1 FROM "Sales" WHERE "OrganizationId" = {org} AND "CustomerId" = {party.Id} AND "Balance" > 0
                    ORDER BY "Id" FOR UPDATE
                    """, ct);
            var sales = await db.Sales.AsNoTracking().Where(s => s.OrganizationId == org && s.CustomerId == party.Id && s.Balance > 0)
                .Select(s => new
                {
                    s.Id, s.Number, s.CreatedAt,
                    Owed = s.Balance - db.Returns.Where(r => r.OrganizationId == org && r.SaleId == s.Id).Sum(r => r.Credit)
                        - db.SettlementAllocations.Where(a => a.OrganizationId == org && a.SaleId == s.Id).Sum(a => a.Amount)
                }).ToListAsync(ct);
            return sales.Where(s => s.Owed > 0).OrderBy(s => s.CreatedAt).ThenBy(s => s.Id)
                .Select(s => new OpenBill(s.Id, s.Number, s.CreatedAt, s.Owed)).ToList();
        }
        if (lockRows)
            await db.Database.ExecuteSqlAsync($"""
                SELECT 1 FROM "Purchases" WHERE "OrganizationId" = {org} AND "SupplierId" = {party.Id} AND "Balance" > 0
                ORDER BY "Id" FOR UPDATE
                """, ct);
        var purchases = await db.Purchases.AsNoTracking().Where(p => p.OrganizationId == org && p.SupplierId == party.Id && p.Balance > 0)
            .Select(p => new
            {
                p.Id, p.Number, p.CreatedAt,
                Owed = p.Balance - db.Returns.Where(r => r.OrganizationId == org && r.PurchaseId == p.Id).Sum(r => r.Credit)
                    - db.SettlementAllocations.Where(a => a.OrganizationId == org && a.PurchaseId == p.Id).Sum(a => a.Amount)
            }).ToListAsync(ct);
        return purchases.Where(p => p.Owed > 0).OrderBy(p => p.CreatedAt).ThenBy(p => p.Id)
            .Select(p => new OpenBill(p.Id, p.Number, p.CreatedAt, p.Owed)).ToList();
    }

    /// <summary>What a customer owes the business, or the business owes a supplier, across all branches.</summary>
    private static async Task<decimal> PartyBalance(MarketDb db, Actor actor, Guid partyId, PartyKind kind,
        CancellationToken ct)
    {
        var org = actor.OrganizationId;
        var billed = kind == PartyKind.Customer
            ? await db.Sales.Where(s => s.OrganizationId == org && s.CustomerId == partyId).SumAsync(s => s.Balance, ct)
            : await db.Purchases.Where(p => p.OrganizationId == org && p.SupplierId == partyId).SumAsync(p => p.Balance, ct);
        var returned = await db.Returns.Where(r => r.OrganizationId == org && r.PartyId == partyId).SumAsync(r => r.Credit, ct);
        var settled = await db.Settlements.Where(s => s.OrganizationId == org && s.PartyId == partyId).SumAsync(s => s.Amount, ct);
        return billed - returned - settled;
    }

    private static async Task<IResult> ListSettlements(Guid branchId, PartyKind kind, int? before, HttpContext http,
        MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var query = db.Settlements.AsNoTracking()
            .Where(s => s.OrganizationId == actor.OrganizationId && s.BranchId == branchId && s.Kind == kind);
        if (before is { } cursor)
            query = query.Where(s => s.Number < cursor);
        var rows = await query.OrderByDescending(s => s.Number).Take(PageSize + 1)
            .Select(s => new
            {
                s.Id, s.Number, s.PartyId, s.Amount, s.CreatedAt,
                Party = db.Parties.Where(p => p.OrganizationId == s.OrganizationId && p.Id == s.PartyId).Select(p => p.Name).First()
            }).ToListAsync(ct);
        var documentKind = kind == PartyKind.Customer ? DocumentKind.Collection : DocumentKind.SupplierPayment;
        var items = rows.Take(PageSize).Select(s => new SettlementSummary(s.Id, Display(documentKind, s.Number), kind,
            s.PartyId, s.Party, s.Amount, s.CreatedAt)).ToList();
        return Results.Ok(new SettlementPage(items, rows.Count > PageSize ? rows[PageSize - 1].Number : null));
    }

    private static async Task<IResult> GetSettlement(Guid branchId, Guid id, HttpContext http, MarketDb db,
        CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var document = await SettlementDocumentOf(db, actor, id, ct);
        return document is null || document.BranchId != branchId ? Results.NotFound() : Results.Ok(document);
    }

    private static async Task<SettlementDocument?> SettlementDocumentOf(MarketDb db, Actor actor, Guid id,
        CancellationToken ct)
    {
        var settlement = await db.Settlements.AsNoTracking().AsSplitQuery().Include(s => s.Payments).Include(s => s.Allocations)
            .SingleOrDefaultAsync(s => s.OrganizationId == actor.OrganizationId && s.Id == id, ct);
        if (settlement is null)
            return null;
        var (_, party, creator) = await Names(db, actor, [], settlement.PartyId, settlement.CreatedBy, ct);
        var customer = settlement.Kind == PartyKind.Customer;
        var billIds = settlement.Allocations.Select(a => (customer ? a.SaleId : a.PurchaseId)!.Value).ToArray();
        var numbers = customer
            ? await db.Sales.AsNoTracking().Where(s => s.OrganizationId == actor.OrganizationId && billIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => (Number: Display(DocumentKind.Sale, s.Number), s.CreatedAt), ct)
            : await db.Purchases.AsNoTracking().Where(p => p.OrganizationId == actor.OrganizationId && billIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => (Number: Display(DocumentKind.Purchase, p.Number), p.CreatedAt), ct);
        var kind = customer ? DocumentKind.Collection : DocumentKind.SupplierPayment;
        return new SettlementDocument(settlement.Id, Display(kind, settlement.Number), settlement.Kind, settlement.BranchId,
            settlement.PartyId, party!, settlement.BusinessDate, settlement.Amount,
            await PartyBalance(db, actor, settlement.PartyId, settlement.Kind, ct), settlement.Note, creator,
            settlement.CreatedAt, settlement.Payments.OrderBy(p => p.Mode).Select(p => new PaymentInfo(p.Mode, p.Amount)).ToList(),
            settlement.Allocations.Select(a => (customer ? a.SaleId : a.PurchaseId)!.Value)
                .Zip(settlement.Allocations, (billId, a) => new AllocationInfo(billId, numbers[billId].Number, a.Amount))
                .OrderBy(a => numbers[a.BillId].CreatedAt).ThenBy(a => a.BillNumber).ToList());
    }

    private static async Task<IResult> Statement(Guid id, HttpContext http, MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await HasAnyBranch(db, actor, ct))
            return Results.Forbid();
        var org = actor.OrganizationId;
        var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(p => p.OrganizationId == org && p.Id == id, ct);
        if (party is null)
            return Results.NotFound();
        var customer = party.Kind == PartyKind.Customer;
        var bills = customer
            ? await db.Sales.AsNoTracking().Where(s => s.OrganizationId == org && s.CustomerId == id)
                .Select(s => new LedgerRow(DocumentKind.Sale, s.Id, s.BranchId, s.Number, s.BusinessDate, s.CreatedAt,
                    s.Total, s.Balance)).ToListAsync(ct)
            : await db.Purchases.AsNoTracking().Where(p => p.OrganizationId == org && p.SupplierId == id)
                .Select(p => new LedgerRow(DocumentKind.Purchase, p.Id, p.BranchId, p.Number, p.BusinessDate,
                    p.CreatedAt, p.Total, p.Balance)).ToListAsync(ct);
        var returns = await db.Returns.AsNoTracking().Where(r => r.OrganizationId == org && r.PartyId == id)
            .Select(r => new LedgerRow(r.Kind, r.Id, r.BranchId, r.Number, r.BusinessDate, r.CreatedAt, r.Total,
                -r.Credit)).ToListAsync(ct);
        var settlementKind = customer ? DocumentKind.Collection : DocumentKind.SupplierPayment;
        var settlements = await db.Settlements.AsNoTracking().Where(s => s.OrganizationId == org && s.PartyId == id)
            .Select(s => new LedgerRow(settlementKind, s.Id, s.BranchId, s.Number, s.BusinessDate, s.CreatedAt,
                s.Amount, -s.Amount)).ToListAsync(ct);

        var running = 0m;
        var entries = bills.Concat(returns).Concat(settlements).OrderBy(e => e.CreatedAt).ThenBy(e => e.Id)
            .Select(e =>
            {
                running += e.Change;
                return new StatementEntry(e.Kind, e.Id, e.BranchId, Display(e.Kind, e.Number), e.BusinessDate,
                    e.CreatedAt, e.Total, e.Change, running);
            }).ToList();
        const int size = 100;
        var shown = entries.TakeLast(size).Reverse().ToList();
        var opening = shown.Count > 0 ? shown[^1].BalanceAfter - shown[^1].Change : 0m;
        return Results.Ok(new PartyStatement(new PartyInfo(party.Id, party.Kind, party.Name, party.Phone, party.Address,
            party.Active, running), opening, shown));
    }
}
