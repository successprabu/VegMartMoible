using Microsoft.EntityFrameworkCore;
using Npgsql;
using VegMarket.Application;
using VegMarket.Domain;
using VegMarket.Persistence;

namespace VegMarket.Api;

/// <summary>Customers, suppliers, purchase and sale posting, stock on hand and the stock ledger.</summary>
internal static partial class TradeEndpoints
{
    private const int PageSize = 30;

    public static void MapTrade(this RouteGroupBuilder api)
    {
        var parties = api.MapGroup("/parties").RequireAuthorization().WithTags("Customers and suppliers");
        parties.MapGet("", ListParties);
        parties.MapPost("", AddParty);
        parties.MapPut("/{id:guid}", UpdateParty);

        var branch = api.MapGroup("/branches/{branchId:guid}").RequireAuthorization();
        branch.MapPost("/purchases", PostPurchase).WithTags("Purchases");
        branch.MapGet("/purchases", ListPurchases).WithTags("Purchases");
        branch.MapGet("/purchases/{id:guid}", GetPurchase).WithTags("Purchases");
        branch.MapPost("/sales", PostSale).WithTags("Sales");
        branch.MapGet("/sales", ListSales).WithTags("Sales");
        branch.MapGet("/sales/{id:guid}", GetSale).WithTags("Sales");
        branch.MapGet("/stock", ListStock).WithTags("Stock");
        branch.MapGet("/stock/{productId:guid}/movements", ListMovements).WithTags("Stock");
        branch.MapGet("/today", Today).WithTags("Stock");
        MapReturnsAndStock(branch);
        MapSettlements(api, branch);
        MapOperations(api, branch);
        MapTransfers(api, branch);
        MapReports(api);
    }

    // ----- Customers and suppliers -----

    private static async Task<IResult> ListParties(PartyKind kind, string? search, HttpContext http, MarketDb db,
        CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await HasAnyBranch(db, actor, ct))
            return Results.Forbid();
        if (search is { Length: > 80 })
            return Results.BadRequest();
        var manager = actor.Role != AccountRole.Staff;
        var query = db.Parties.AsNoTracking().Where(p => p.OrganizationId == actor.OrganizationId && p.Kind == kind
            && (manager || p.Active));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = Like(search);
            query = query.Where(p => EF.Functions.ILike(p.Name, pattern, "\\") ||
                (p.Phone != null && EF.Functions.ILike(p.Phone, pattern, "\\")));
        }
        return Results.Ok(await query.OrderBy(p => p.Name).ThenBy(p => p.Id).Take(50)
            .Select(p => new PartyInfo(p.Id, p.Kind, p.Name, p.Phone, p.Address, p.Active,
                (p.Kind == PartyKind.Customer
                    ? db.Sales.Where(s => s.OrganizationId == p.OrganizationId && s.CustomerId == p.Id).Sum(s => s.Balance)
                    : db.Purchases.Where(s => s.OrganizationId == p.OrganizationId && s.SupplierId == p.Id).Sum(s => s.Balance))
                - db.Returns.Where(r => r.OrganizationId == p.OrganizationId && r.PartyId == p.Id).Sum(r => r.Credit)
                - db.Settlements.Where(s => s.OrganizationId == p.OrganizationId && s.PartyId == p.Id).Sum(s => s.Amount)))
            .ToListAsync(ct));
    }

    private static async Task<IResult> AddParty(CreateParty input, CreatePartyValidator validator, HttpContext http,
        MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await HasAnyBranch(db, actor, ct))
            return Results.Forbid();
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        var now = clock.GetUtcNow();
        var party = new Party
        {
            OrganizationId = actor.OrganizationId, Kind = input.Kind, Name = input.Name.Trim(),
            Phone = Optional(input.Phone), Address = Optional(input.Address), CreatedBy = actor.Id, CreatedAt = now
        };
        db.Add(party);
        BusinessEndpoints.Audit(db, actor, party.Id, "party.created", now);
        await db.SaveChangesAsync(ct);
        return Results.Json(new PartyInfo(party.Id, party.Kind, party.Name, party.Phone, party.Address, true, 0),
            statusCode: 201);
    }

    private static async Task<IResult> UpdateParty(Guid id, SaveParty input, SavePartyValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (actor.Role == AccountRole.Staff || !await HasAnyBranch(db, actor, ct))
            return Results.Forbid();
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        var party = await db.Parties.SingleOrDefaultAsync(p => p.OrganizationId == actor.OrganizationId && p.Id == id, ct);
        if (party is null)
            return Results.NotFound();
        var now = clock.GetUtcNow();
        party.Name = input.Name.Trim();
        party.Phone = Optional(input.Phone);
        party.Address = Optional(input.Address);
        party.Active = input.Active;
        party.UpdatedAt = now;
        party.UpdatedBy = actor.Id;
        BusinessEndpoints.Audit(db, actor, id, "party.updated", now);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ----- Purchases -----

    private static async Task<IResult> PostPurchase(Guid branchId, PostPurchase input, PostPurchaseValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        if (await Replay(db.Purchases, actor, branchId, input.ClientRequestId, ct) is { } replayed)
            return replayed == Guid.Empty ? Duplicate() : Results.Ok(await PurchaseDocument(db, actor, replayed, ct));

        var productIds = input.Lines.Select(l => l.ProductId).Distinct().Order().ToArray();
        if (!await ActiveProducts(db, actor, productIds, ct))
            return Invalid("lines", "One or more products are unavailable.");
        if (input.SupplierId is { } supplierId && !await ActiveParty(db, actor, supplierId, PartyKind.Supplier, ct))
            return Invalid("partyId", "The selected supplier is unavailable.");

        var now = clock.GetUtcNow();
        if (await BillDate(db, actor, branchId, now, input.BilledAt, ct) is not { } date)
            return Invalid("billedAt", OfflineLimit);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var balances = await EnsureAndLockBalances(db, actor, branchId, productIds, ct);
        var number = await NextNumber(db, actor, branchId, DocumentKind.Purchase, ct);

        var purchase = new Purchase
        {
            OrganizationId = actor.OrganizationId, BranchId = branchId, Number = number,
            ClientRequestId = input.ClientRequestId, SupplierId = input.SupplierId, BusinessDate = date,
            Total = TradeTotal(input.Lines), Paid = input.Payments.Sum(p => p.Amount),
            Balance = TradeTotal(input.Lines) - input.Payments.Sum(p => p.Amount),
            TransportCharges = input.TransportCharges, Note = Optional(input.Note), CreatedBy = actor.Id, CreatedAt = now,
            Payments = input.Payments.Select(p => new PurchasePayment { Mode = p.Mode, Amount = p.Amount }).ToList()
        };
        foreach (var (item, index) in input.Lines.Select((item, index) => (item, index)))
        {
            var line = new PurchaseLine
            {
                OrganizationId = actor.OrganizationId, LineNumber = index + 1, ProductId = item.ProductId,
                Quantity = item.Quantity, Rate = item.Rate, Discount = item.Discount,
                Amount = Money.Line(item.Quantity, item.Rate, item.Discount)
            };
            purchase.Lines.Add(line);
            var balance = balances[item.ProductId];
            balance.Quantity += line.Quantity;
            balance.Value += line.Amount;
            db.StockLayers.Add(new StockLayer
            {
                OrganizationId = actor.OrganizationId, BranchId = branchId, ProductId = item.ProductId,
                SourceLineId = line.Id, Quantity = line.Quantity, RemainingQuantity = line.Quantity,
                RemainingValue = line.Amount, CreatedAt = now
            });
            db.StockMovements.Add(Movement(actor, branchId, purchase.Id, number, MovementKind.Purchase, item.ProductId,
                line.Quantity, line.Amount, balance.Quantity, date, now));
        }
        db.Purchases.Add(purchase);
        BusinessEndpoints.Audit(db, actor, purchase.Id, "purchase.posted", now);
        if (await SaveOrReplay(db, ct))
            return await AfterRace(db.Purchases, db, actor, branchId, input.ClientRequestId, PurchaseDocument, ct);
        await transaction.CommitAsync(ct);
        return Results.Json(await PurchaseDocument(db, actor, purchase.Id, ct), statusCode: 201);
    }

    private static async Task<IResult> ListPurchases(Guid branchId, int? before, HttpContext http, MarketDb db,
        CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var query = db.Purchases.AsNoTracking().Where(p => p.OrganizationId == actor.OrganizationId && p.BranchId == branchId);
        if (before is { } cursor)
            query = query.Where(p => p.Number < cursor);
        var rows = await query.OrderByDescending(p => p.Number).Take(PageSize + 1)
            .Select(p => new
            {
                p.Id, p.Number, p.Total, p.Balance, p.CreatedAt, Items = p.Lines.Count,
                Party = db.Parties.Where(s => s.OrganizationId == p.OrganizationId && s.Id == p.SupplierId)
                    .Select(s => s.Name).FirstOrDefault()
            }).ToListAsync(ct);
        var items = rows.Take(PageSize).Select(p => new TradeSummary(p.Id, Display(DocumentKind.Purchase, p.Number),
            p.Party, p.Total, p.Balance, p.Items, p.CreatedAt)).ToList();
        return Results.Ok(new TradePage(items, rows.Count > PageSize ? rows[PageSize - 1].Number : null));
    }

    private static async Task<IResult> GetPurchase(Guid branchId, Guid id, HttpContext http, MarketDb db,
        CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var document = await PurchaseDocument(db, actor, id, ct);
        return document is null || document.BranchId != branchId ? Results.NotFound() : Results.Ok(document);
    }

    // ----- Sales -----

    private static async Task<IResult> PostSale(Guid branchId, PostSale input, PostSaleValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        if (await Replay(db.Sales, actor, branchId, input.ClientRequestId, ct) is { } replayed)
            return replayed == Guid.Empty ? Duplicate() : Results.Ok(await SaleDocument(db, actor, replayed, ct));

        var productIds = input.Lines.Select(l => l.ProductId).Distinct().Order().ToArray();
        if (!await ActiveProducts(db, actor, productIds, ct))
            return Invalid("lines", "One or more products are unavailable.");
        if (input.CustomerId is { } customerId && !await ActiveParty(db, actor, customerId, PartyKind.Customer, ct))
            return Invalid("partyId", "The selected customer is unavailable.");

        var now = clock.GetUtcNow();
        if (await BillDate(db, actor, branchId, now, input.BilledAt, ct) is not { } date)
            return Invalid("billedAt", OfflineLimit);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var balances = await LockBalances(db, actor, branchId, productIds, ct);
        var shortages = input.Lines.GroupBy(l => l.ProductId)
            .Select(g => new
            {
                ProductId = g.Key, Requested = g.Sum(l => l.Quantity),
                Available = balances.TryGetValue(g.Key, out var b) ? b.Quantity : 0m
            })
            .Where(x => x.Requested > x.Available).ToList();
        if (shortages.Count > 0)
            return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Not enough stock.",
                extensions: new Dictionary<string, object?> { ["shortages"] = shortages });

        var layers = (await db.StockLayers.Where(l => l.OrganizationId == actor.OrganizationId && l.BranchId == branchId
                && productIds.Contains(l.ProductId) && l.RemainingQuantity > 0)
            .OrderBy(l => l.CreatedAt).ThenBy(l => l.Id).ToListAsync(ct))
            .GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => new Queue<StockLayer>(g));
        var number = await NextNumber(db, actor, branchId, DocumentKind.Sale, ct);
        var total = TradeTotal(input.Lines);
        var paid = input.Payments.Sum(p => p.Amount);
        var lines = new List<SaleLine>();
        var saleId = Guid.CreateVersion7();
        foreach (var (item, index) in input.Lines.Select((item, index) => (item, index)))
        {
            var line = new SaleLine
            {
                OrganizationId = actor.OrganizationId, LineNumber = index + 1, ProductId = item.ProductId,
                Quantity = item.Quantity, Rate = item.Rate, Discount = item.Discount,
                Amount = Money.Line(item.Quantity, item.Rate, item.Discount)
            };
            var queue = layers[item.ProductId];
            for (var needed = line.Quantity; needed > 0;)
            {
                var (taken, cost) = queue.Peek().Take(needed);
                if (queue.Peek().RemainingQuantity == 0)
                    queue.Dequeue();
                needed -= taken;
                line.Cost += cost;
            }
            var balance = balances[item.ProductId];
            balance.Quantity -= line.Quantity;
            balance.Value -= line.Cost;
            lines.Add(line);
            db.StockMovements.Add(Movement(actor, branchId, saleId, number, MovementKind.Sale, item.ProductId,
                -line.Quantity, -line.Cost, balance.Quantity, date, now));
        }
        var sale = new Sale
        {
            Id = saleId, OrganizationId = actor.OrganizationId, BranchId = branchId, Number = number,
            ClientRequestId = input.ClientRequestId, CustomerId = input.CustomerId, BusinessDate = date,
            Total = total, Paid = paid, Balance = total - paid, CostOfGoods = lines.Sum(l => l.Cost),
            Note = Optional(input.Note), CreatedBy = actor.Id, CreatedAt = now, Lines = lines,
            Payments = input.Payments.Select(p => new SalePayment { Mode = p.Mode, Amount = p.Amount }).ToList()
        };
        db.Sales.Add(sale);
        BusinessEndpoints.Audit(db, actor, sale.Id, "sale.posted", now);
        if (await SaveOrReplay(db, ct))
            return await AfterRace(db.Sales, db, actor, branchId, input.ClientRequestId, SaleDocument, ct);
        await transaction.CommitAsync(ct);
        return Results.Json(await SaleDocument(db, actor, sale.Id, ct), statusCode: 201);
    }

    private static async Task<IResult> ListSales(Guid branchId, int? before, HttpContext http, MarketDb db,
        CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var query = db.Sales.AsNoTracking().Where(s => s.OrganizationId == actor.OrganizationId && s.BranchId == branchId);
        if (before is { } cursor)
            query = query.Where(s => s.Number < cursor);
        var rows = await query.OrderByDescending(s => s.Number).Take(PageSize + 1)
            .Select(s => new
            {
                s.Id, s.Number, s.Total, s.Balance, s.CreatedAt, Items = s.Lines.Count,
                Party = db.Parties.Where(c => c.OrganizationId == s.OrganizationId && c.Id == s.CustomerId)
                    .Select(c => c.Name).FirstOrDefault()
            }).ToListAsync(ct);
        var items = rows.Take(PageSize).Select(s => new TradeSummary(s.Id, Display(DocumentKind.Sale, s.Number),
            s.Party, s.Total, s.Balance, s.Items, s.CreatedAt)).ToList();
        return Results.Ok(new TradePage(items, rows.Count > PageSize ? rows[PageSize - 1].Number : null));
    }

    private static async Task<IResult> GetSale(Guid branchId, Guid id, HttpContext http, MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var document = await SaleDocument(db, actor, id, ct);
        return document is null || document.BranchId != branchId ? Results.NotFound() : Results.Ok(document);
    }

    // ----- Stock -----

    private static async Task<IResult> ListStock(Guid branchId, string? search, string? after, bool? inStock, bool? low,
        HttpContext http, MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (search is { Length: > 80 } || after is { Length: > 32 })
            return Results.BadRequest();
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var query =
            from p in db.Products.AsNoTracking()
            where p.OrganizationId == actor.OrganizationId
            join b in db.StockBalances.AsNoTracking().Where(b => b.OrganizationId == actor.OrganizationId && b.BranchId == branchId)
                on p.Id equals b.ProductId into joined
            from b in joined.DefaultIfEmpty()
            join o in db.BranchProducts.AsNoTracking().Where(o => o.OrganizationId == actor.OrganizationId && o.BranchId == branchId)
                on p.Id equals o.ProductId into overrides
            from o in overrides.DefaultIfEmpty()
            select new
            {
                Product = p, Quantity = b == null ? 0m : b.Quantity, Value = b == null ? 0m : b.Value,
                Retail = o == null ? null : o.RetailPrice, Wholesale = o == null ? null : o.WholesalePrice,
                Minimum = o == null ? null : o.MinimumStock
            };
        query = inStock == true ? query.Where(x => x.Quantity > 0) : query.Where(x => x.Product.Active || x.Quantity > 0);
        if (low == true)
            query = query.Where(x => x.Product.Active && x.Minimum != null && x.Quantity <= x.Minimum);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = Like(search);
            query = query.Where(x => EF.Functions.ILike(x.Product.Name, pattern, "\\") ||
                EF.Functions.ILike(x.Product.Code, pattern, "\\"));
        }
        if (!string.IsNullOrEmpty(after))
            query = query.Where(x => x.Product.Code.CompareTo(after) > 0);
        var items = await query.OrderBy(x => x.Product.Code).Take(PageSize + 1)
            .Select(x => new StockItem(x.Product.Id, x.Product.Code, x.Product.Name, x.Product.Unit, x.Quantity,
                SeesCost(actor) ? x.Value : null, x.Retail ?? x.Product.RetailPrice, x.Wholesale ?? x.Product.WholesalePrice,
                x.Retail, x.Wholesale, x.Minimum, x.Minimum != null && x.Quantity <= x.Minimum))
            .ToListAsync(ct);
        var more = items.Count > PageSize;
        if (more)
            items.RemoveAt(PageSize);
        return Results.Ok(new StockPage(items, more ? items[^1].Code : null));
    }

    private static async Task<IResult> ListMovements(Guid branchId, Guid productId, long? before, HttpContext http,
        MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var query = db.StockMovements.AsNoTracking().Where(m => m.OrganizationId == actor.OrganizationId
            && m.BranchId == branchId && m.ProductId == productId);
        if (before is { } cursor)
            query = query.Where(m => m.Id < cursor);
        const int size = 50;
        var rows = await query.OrderByDescending(m => m.Id).Take(size + 1).ToListAsync(ct);
        var items = rows.Take(size).Select(m => new MovementInfo(m.Id, m.Kind, Display(DocumentOf(m.Kind), m.DocumentNumber),
            m.Quantity, SeesCost(actor) ? m.Value : null, m.QuantityAfter, m.BusinessDate, m.CreatedAt)).ToList();
        return Results.Ok(new MovementPage(items, rows.Count > size ? rows[size - 1].Id : null));
    }

    private static async Task<IResult> Today(Guid branchId, HttpContext http, MarketDb db, TimeProvider clock,
        CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var date = await BusinessDate(db, actor, clock.GetUtcNow(), ct);
        var sales = await db.Sales.AsNoTracking()
            .Where(s => s.OrganizationId == actor.OrganizationId && s.BranchId == branchId && s.BusinessDate == date)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Total = g.Sum(s => s.Total), Cost = g.Sum(s => s.CostOfGoods),
                Credit = g.Sum(s => s.Balance) })
            .SingleOrDefaultAsync(ct);
        var purchases = await db.Purchases.AsNoTracking()
            .Where(p => p.OrganizationId == actor.OrganizationId && p.BranchId == branchId && p.BusinessDate == date)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Total = g.Sum(p => p.Total), Transport = g.Sum(p => p.TransportCharges),
                Credit = g.Sum(p => p.Balance) })
            .SingleOrDefaultAsync(ct);
        var returns = await db.Returns.AsNoTracking()
            .Where(r => r.OrganizationId == actor.OrganizationId && r.BranchId == branchId && r.BusinessDate == date)
            .GroupBy(r => r.Kind)
            .Select(g => new { Kind = g.Key, Total = g.Sum(r => r.Total), Cost = g.Sum(r => r.Cost) })
            .ToListAsync(ct);
        var saleReturns = returns.SingleOrDefault(r => r.Kind == DocumentKind.SaleReturn);
        var purchaseReturns = returns.SingleOrDefault(r => r.Kind == DocumentKind.PurchaseReturn);
        var stockValue = await db.StockBalances.AsNoTracking()
            .Where(b => b.OrganizationId == actor.OrganizationId && b.BranchId == branchId).SumAsync(b => b.Value, ct);
        var lowStock = await LowStockCount(db, actor, branchId, ct);
        var settlements = await db.Settlements.AsNoTracking()
            .Where(s => s.OrganizationId == actor.OrganizationId && s.BranchId == branchId && s.BusinessDate == date)
            .GroupBy(s => s.Kind).Select(g => new { Kind = g.Key, Total = g.Sum(s => s.Amount) }).ToListAsync(ct);
        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.OrganizationId == actor.OrganizationId && e.BranchId == branchId && e.BusinessDate == date
                && e.VoidedAt == null).SumAsync(e => e.Amount, ct);
        var stockLoss = -await db.StockAdjustments.AsNoTracking()
            .Where(a => a.OrganizationId == actor.OrganizationId && a.BranchId == branchId && a.BusinessDate == date)
            .SumAsync(a => a.Value, ct);
        stockLoss += await db.StockTransferLines.AsNoTracking()
            .Where(l => l.OrganizationId == actor.OrganizationId && db.StockTransfers.Any(t => t.OrganizationId == l.OrganizationId
                && t.Id == l.TransferId && t.ToBranchId == branchId && t.ReceiptDate == date))
            .SumAsync(l => l.Cost - l.ReceivedValue, ct);
        var closed = await db.DailyClosings.AsNoTracking()
            .AnyAsync(c => c.OrganizationId == actor.OrganizationId && c.BranchId == branchId && c.BusinessDate == date, ct);
        var cost = SeesCost(actor);
        var netCost = (sales?.Cost ?? 0) - (saleReturns?.Cost ?? 0);
        var netSales = (sales?.Total ?? 0) - (saleReturns?.Total ?? 0);
        return Results.Ok(new DaySummary(date, sales?.Count ?? 0, sales?.Total ?? 0, cost ? netCost : null,
            cost ? netSales - netCost : null, sales?.Credit ?? 0, purchases?.Count ?? 0,
            purchases?.Total ?? 0, purchases?.Transport ?? 0, purchases?.Credit ?? 0, cost ? stockValue : null,
            saleReturns?.Total ?? 0, purchaseReturns?.Total ?? 0, lowStock,
            settlements.SingleOrDefault(s => s.Kind == PartyKind.Customer)?.Total ?? 0,
            settlements.SingleOrDefault(s => s.Kind == PartyKind.Supplier)?.Total ?? 0, expenses,
            cost ? stockLoss : null,
            cost ? netSales - netCost - expenses - (purchases?.Transport ?? 0) - stockLoss : null, closed));
    }

    // ----- Shared posting helpers -----

    private static decimal TradeTotal(TradeLineInput[] lines) => lines.Sum(l => Money.Line(l.Quantity, l.Rate, l.Discount));

    private static string Display(DocumentKind kind, int number) => kind switch
    {
        DocumentKind.Sale => $"S-{number:D5}",
        DocumentKind.Purchase => $"P-{number:D5}",
        DocumentKind.SaleReturn => $"SR-{number:D5}",
        DocumentKind.PurchaseReturn => $"PR-{number:D5}",
        DocumentKind.Collection => $"RC-{number:D5}",
        DocumentKind.SupplierPayment => $"PY-{number:D5}",
        DocumentKind.Expense => $"E-{number:D5}",
        DocumentKind.Transfer => $"T-{number:D5}",
        _ => $"A-{number:D5}"
    };

    private static DocumentKind DocumentOf(MovementKind kind) => kind switch
    {
        MovementKind.Sale => DocumentKind.Sale,
        MovementKind.Purchase => DocumentKind.Purchase,
        MovementKind.SaleReturn => DocumentKind.SaleReturn,
        MovementKind.PurchaseReturn => DocumentKind.PurchaseReturn,
        MovementKind.TransferOut or MovementKind.TransferIn => DocumentKind.Transfer,
        _ => DocumentKind.Adjustment
    };

    private static StockMovement Movement(Actor actor, Guid branchId, Guid documentId, int number, MovementKind kind,
        Guid productId, decimal quantity, decimal value, decimal after, DateOnly date, DateTimeOffset now) => new()
    {
        OrganizationId = actor.OrganizationId, BranchId = branchId, ProductId = productId, Kind = kind,
        DocumentId = documentId, DocumentNumber = number, Quantity = quantity, Value = value, QuantityAfter = after,
        BusinessDate = date, CreatedBy = actor.Id, CreatedAt = now
    };

    /// <summary>Creates any missing balance rows for these products, then locks them in product order.</summary>
    private static async Task<Dictionary<Guid, StockBalance>> EnsureAndLockBalances(MarketDb db, Actor actor,
        Guid branchId, Guid[] productIds, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "StockBalances" ("OrganizationId", "BranchId", "ProductId", "Quantity", "Value")
            SELECT {actor.OrganizationId}, {branchId}, id, 0, 0 FROM unnest({productIds}) WITH ORDINALITY AS p(id, n)
            ORDER BY n ON CONFLICT DO NOTHING
            """, ct);
        return await LockBalances(db, actor, branchId, productIds, ct);
    }

    /// <summary>Locks the branch's balance rows for these products, in product order to avoid deadlocks.</summary>
    private static async Task<Dictionary<Guid, StockBalance>> LockBalances(MarketDb db, Actor actor, Guid branchId,
        Guid[] productIds, CancellationToken ct) =>
        (await db.StockBalances.FromSql($"""
            SELECT * FROM "StockBalances"
            WHERE "OrganizationId" = {actor.OrganizationId} AND "BranchId" = {branchId} AND "ProductId" = ANY({productIds})
            ORDER BY "ProductId" FOR UPDATE
            """).ToListAsync(ct)).ToDictionary(b => b.ProductId);

    private static async Task<int> NextNumber(MarketDb db, Actor actor, Guid branchId, DocumentKind kind,
        CancellationToken ct)
    {
        var name = kind.ToString();
        var numbers = await db.Database.SqlQuery<int>($"""
            INSERT INTO "DocumentCounters" ("OrganizationId", "BranchId", "Kind", "Last")
            VALUES ({actor.OrganizationId}, {branchId}, {name}, 1)
            ON CONFLICT ("OrganizationId", "BranchId", "Kind")
            DO UPDATE SET "Last" = "DocumentCounters"."Last" + 1
            RETURNING "Last" AS "Value"
            """).ToListAsync(ct);
        return numbers.Single();
    }

    /// <summary>Returns the id of a document already posted with this request id, or Guid.Empty if it was
    /// posted to another branch, or null if there is none.</summary>
    private static async Task<Guid?> Replay<T>(DbSet<T> documents, Actor actor, Guid branchId, Guid requestId,
        CancellationToken ct) where T : class
    {
        var match = await documents.AsNoTracking()
            .Where(d => EF.Property<Guid>(d, nameof(Sale.OrganizationId)) == actor.OrganizationId
                && EF.Property<Guid>(d, nameof(Sale.ClientRequestId)) == requestId)
            .Select(d => new { Id = EF.Property<Guid>(d, nameof(Sale.Id)), Branch = EF.Property<Guid>(d, nameof(Sale.BranchId)) })
            .SingleOrDefaultAsync(ct);
        return match is null ? null : match.Branch == branchId ? match.Id : Guid.Empty;
    }

    /// <summary>Saves; returns true when a concurrent request with the same request id won the race.</summary>
    private static async Task<bool> SaveOrReplay(MarketDb db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return false;
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: { } constraint
        } && constraint.EndsWith("_ClientRequestId", StringComparison.Ordinal))
        {
            return true;
        }
    }

    private static async Task<IResult> AfterRace<T, TDocument>(DbSet<T> documents, MarketDb db, Actor actor, Guid branchId,
        Guid requestId, Func<MarketDb, Actor, Guid, CancellationToken, Task<TDocument?>> load, CancellationToken ct)
        where T : class
    {
        await db.Database.RollbackTransactionAsync(ct);
        db.ChangeTracker.Clear();
        var id = await Replay(documents, actor, branchId, requestId, ct);
        return id is { } found && found != Guid.Empty ? Results.Ok(await load(db, actor, found, ct)) : Duplicate();
    }

    private static IResult Duplicate() => Results.Problem(statusCode: StatusCodes.Status409Conflict,
        title: "This request id was already used for another branch.");

    private static async Task<TradeDocument?> PurchaseDocument(MarketDb db, Actor actor, Guid id, CancellationToken ct)
    {
        var purchase = await db.Purchases.AsNoTracking().AsSplitQuery().Include(p => p.Lines).Include(p => p.Payments)
            .SingleOrDefaultAsync(p => p.OrganizationId == actor.OrganizationId && p.Id == id, ct);
        if (purchase is null)
            return null;
        var (products, party, creator) = await Names(db, actor, purchase.Lines.Select(l => l.ProductId),
            purchase.SupplierId, purchase.CreatedBy, ct);
        var returns = await ReturnsOf(db, actor, null, purchase.Id, Display(DocumentKind.Purchase, purchase.Number), party, ct);
        var settled = await db.SettlementAllocations.AsNoTracking()
            .Where(a => a.OrganizationId == actor.OrganizationId && a.PurchaseId == purchase.Id).SumAsync(a => a.Amount, ct);
        return new TradeDocument(purchase.Id, Display(DocumentKind.Purchase, purchase.Number), purchase.BranchId,
            purchase.SupplierId, party, purchase.BusinessDate, purchase.Total, purchase.Paid, purchase.Balance,
            purchase.TransportCharges, null, purchase.Note, creator, purchase.CreatedAt,
            purchase.Lines.OrderBy(l => l.LineNumber).Select(l => new TradeLineInfo(l.ProductId, products[l.ProductId].Code,
                products[l.ProductId].Name, products[l.ProductId].Unit, l.Quantity, l.Rate, l.Discount, l.Amount, null,
                l.LineNumber, returns.Returned.GetValueOrDefault(l.Id).Quantity,
                returns.Returned.GetValueOrDefault(l.Id).Amount)).ToList(),
            purchase.Payments.OrderBy(p => p.Mode).Select(p => new PaymentInfo(p.Mode, p.Amount)).ToList())
        {
            Outstanding = purchase.Balance - returns.Summaries.Sum(r => r.Credit) - settled, Returns = returns.Summaries,
            SettledLater = settled
        };
    }

    private static async Task<TradeDocument?> SaleDocument(MarketDb db, Actor actor, Guid id, CancellationToken ct)
    {
        var sale = await db.Sales.AsNoTracking().AsSplitQuery().Include(s => s.Lines).Include(s => s.Payments)
            .SingleOrDefaultAsync(s => s.OrganizationId == actor.OrganizationId && s.Id == id, ct);
        if (sale is null)
            return null;
        var (products, party, creator) = await Names(db, actor, sale.Lines.Select(l => l.ProductId), sale.CustomerId,
            sale.CreatedBy, ct);
        var returns = await ReturnsOf(db, actor, sale.Id, null, Display(DocumentKind.Sale, sale.Number), party, ct);
        var settled = await db.SettlementAllocations.AsNoTracking()
            .Where(a => a.OrganizationId == actor.OrganizationId && a.SaleId == sale.Id).SumAsync(a => a.Amount, ct);
        return new TradeDocument(sale.Id, Display(DocumentKind.Sale, sale.Number), sale.BranchId, sale.CustomerId, party,
            sale.BusinessDate, sale.Total, sale.Paid, sale.Balance, null, SeesCost(actor) ? sale.CostOfGoods : null,
            sale.Note, creator, sale.CreatedAt,
            sale.Lines.OrderBy(l => l.LineNumber).Select(l => new TradeLineInfo(l.ProductId, products[l.ProductId].Code,
                products[l.ProductId].Name, products[l.ProductId].Unit, l.Quantity, l.Rate, l.Discount, l.Amount,
                SeesCost(actor) ? l.Cost : null, l.LineNumber, returns.Returned.GetValueOrDefault(l.Id).Quantity,
                returns.Returned.GetValueOrDefault(l.Id).Amount)).ToList(),
            sale.Payments.OrderBy(p => p.Mode).Select(p => new PaymentInfo(p.Mode, p.Amount)).ToList())
        {
            Outstanding = sale.Balance - returns.Summaries.Sum(r => r.Credit) - settled, Returns = returns.Summaries,
            SettledLater = settled
        };
    }

    private static async Task<(Dictionary<Guid, Product> Products, string? Party, string Creator)> Names(MarketDb db,
        Actor actor, IEnumerable<Guid> productIds, Guid? partyId, Guid creatorId, CancellationToken ct)
    {
        var ids = productIds.Distinct().ToArray();
        var products = await db.Products.AsNoTracking()
            .Where(p => p.OrganizationId == actor.OrganizationId && ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var party = partyId is { } pid
            ? await db.Parties.AsNoTracking().Where(p => p.OrganizationId == actor.OrganizationId && p.Id == pid)
                .Select(p => p.Name).SingleOrDefaultAsync(ct)
            : null;
        var creator = await db.Users.AsNoTracking().Where(u => u.OrganizationId == actor.OrganizationId && u.Id == creatorId)
            .Select(u => u.Name).SingleAsync(ct);
        return (products, party, creator);
    }

    // ----- Access and lookups -----

    /// <summary>Owners and managers see stock cost and profit; staff see quantities and selling figures only.</summary>
    private static bool SeesCost(Actor actor) => actor.Role != AccountRole.Staff;

    internal static Task<bool> CanUseBranch(MarketDb db, Actor actor, Guid branchId, CancellationToken ct) =>
        actor.IsOwner
            ? db.Branches.AnyAsync(b => b.OrganizationId == actor.OrganizationId && b.Id == branchId, ct)
            : db.UserBranches.AnyAsync(g => g.OrganizationId == actor.OrganizationId && g.UserId == actor.Id
                && g.BranchId == branchId, ct);

    private static Task<bool> HasAnyBranch(MarketDb db, Actor actor, CancellationToken ct) => actor.IsOwner
        ? Task.FromResult(true)
        : db.UserBranches.AnyAsync(g => g.OrganizationId == actor.OrganizationId && g.UserId == actor.Id, ct);

    private static async Task<bool> ActiveProducts(MarketDb db, Actor actor, Guid[] ids, CancellationToken ct) =>
        await db.Products.CountAsync(p => p.OrganizationId == actor.OrganizationId && ids.Contains(p.Id) && p.Active, ct)
            == ids.Length;

    private static Task<bool> ActiveParty(MarketDb db, Actor actor, Guid id, PartyKind kind, CancellationToken ct) =>
        db.Parties.AnyAsync(p => p.OrganizationId == actor.OrganizationId && p.Id == id && p.Kind == kind && p.Active, ct);

    /// <summary>Today's date in the organization's time zone.</summary>
    private static async Task<DateOnly> BusinessDate(MarketDb db, Actor actor, DateTimeOffset now, CancellationToken ct)
    {
        var zoneId = await db.Organizations.AsNoTracking().Where(o => o.Id == actor.OrganizationId)
            .Select(o => o.TimeZone).SingleAsync(ct);
        var zone = TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var found) ? found : TimeZoneInfo.Utc;
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
    }

    private const string OfflineLimit = "Bills made offline must sync within 7 days.";

    /// <summary>
    /// The business day a bill belongs to. A bill made offline keeps the day it was made, up to 7 days back, unless
    /// that day's cash is already closed: then it joins today, because the closing has already counted the drawer.
    /// Null when the offline time is too old or in the future.
    /// </summary>
    private static async Task<DateOnly?> BillDate(MarketDb db, Actor actor, Guid branchId, DateTimeOffset now,
        DateTimeOffset? billedAt, CancellationToken ct)
    {
        var today = await BusinessDate(db, actor, now, ct);
        if (billedAt is not { } at)
            return today;
        if (at > now.AddMinutes(10) || at < now.AddDays(-7))
            return null;
        var date = await BusinessDate(db, actor, at, ct);
        if (date >= today)
            return today;
        var closed = await db.DailyClosings.AnyAsync(c => c.OrganizationId == actor.OrganizationId
            && c.BranchId == branchId && c.BusinessDate == date, ct);
        return closed ? today : date;
    }

    private static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static string Like(string search) =>
        "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    private static string? Optional(string? input) => string.IsNullOrWhiteSpace(input) ? null : input.Trim();
}
