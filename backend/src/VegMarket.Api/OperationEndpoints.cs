using Microsoft.EntityFrameworkCore;
using Npgsql;
using VegMarket.Application;
using VegMarket.Domain;
using VegMarket.Persistence;

namespace VegMarket.Api;

/// <summary>Expenses, wastage and the daily cash closing of a branch.</summary>
internal static partial class TradeEndpoints
{
    private static void MapOperations(RouteGroupBuilder api, RouteGroupBuilder branch)
    {
        api.MapGet("/expense-categories", ExpenseCategoryList).RequireAuthorization().WithTags("Expenses");
        branch.MapPost("/expenses", PostExpense).WithTags("Expenses");
        branch.MapGet("/expenses", ListExpenses).WithTags("Expenses");
        branch.MapPost("/expenses/{id:guid}/void", VoidExpense).WithTags("Expenses");
        branch.MapPost("/wastage", PostWastage).WithTags("Wastage");
        branch.MapGet("/adjustments", ListAdjustments).WithTags("Wastage");
        branch.MapGet("/closing", GetClosing).WithTags("Daily closing");
        branch.MapPost("/closing", PostClosing).WithTags("Daily closing");
    }

    private static readonly AdjustmentReason[] WastageReasons =
        [AdjustmentReason.Damaged, AdjustmentReason.Spoiled, AdjustmentReason.WeightLoss];

    // ----- Expenses -----

    /// <summary>Common categories first, then the business's own, most used first.</summary>
    private static async Task<IResult> ExpenseCategoryList(HttpContext http, MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        var used = await db.Expenses.AsNoTracking().Where(e => e.OrganizationId == actor.OrganizationId)
            .GroupBy(e => e.Category).OrderByDescending(g => g.Count()).Select(g => g.Key).Take(30).ToListAsync(ct);
        return Results.Ok(ExpenseCategories.Common.Concat(used.Where(c => !ExpenseCategories.Common.Contains(c))).ToList());
    }

    private static async Task<IResult> PostExpense(Guid branchId, PostExpense input, PostExpenseValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        if (await Replay(db.Expenses, actor, branchId, input.ClientRequestId, ct) is { } replayed)
            return replayed == Guid.Empty ? Duplicate() : Results.Ok(await ExpenseOf(db, actor, replayed, ct));
        var now = clock.GetUtcNow();
        var date = await BusinessDate(db, actor, now, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var expense = new Expense
        {
            OrganizationId = actor.OrganizationId, BranchId = branchId,
            Number = await NextNumber(db, actor, branchId, DocumentKind.Expense, ct), ClientRequestId = input.ClientRequestId,
            BusinessDate = date, Category = input.Category.Trim(), Amount = input.Amount, Mode = input.Mode,
            Note = Optional(input.Note), CreatedBy = actor.Id, CreatedAt = now
        };
        db.Expenses.Add(expense);
        BusinessEndpoints.Audit(db, actor, expense.Id, "expense.posted", now);
        if (await SaveOrReplay(db, ct))
            return await AfterRace(db.Expenses, db, actor, branchId, input.ClientRequestId, ExpenseOf, ct);
        await transaction.CommitAsync(ct);
        return Results.Json(await ExpenseOf(db, actor, expense.Id, ct), statusCode: 201);
    }

    private static async Task<IResult> ListExpenses(Guid branchId, int? before, HttpContext http, MarketDb db,
        CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var query = db.Expenses.AsNoTracking().Where(e => e.OrganizationId == actor.OrganizationId && e.BranchId == branchId);
        if (before is { } cursor)
            query = query.Where(e => e.Number < cursor);
        var rows = await query.OrderByDescending(e => e.Number).Take(PageSize + 1)
            .Select(e => new
            {
                Expense = e,
                Creator = db.Users.Where(u => u.OrganizationId == e.OrganizationId && u.Id == e.CreatedBy).Select(u => u.Name).First()
            }).ToListAsync(ct);
        var items = rows.Take(PageSize).Select(r => ExpenseInfoOf(r.Expense, r.Creator)).ToList();
        return Results.Ok(new ExpensePage(items, rows.Count > PageSize ? rows[PageSize - 1].Expense.Number : null));
    }

    private static async Task<IResult> VoidExpense(Guid branchId, Guid id, HttpContext http, MarketDb db,
        TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        if (actor.Role == AccountRole.Staff)
            return Results.Forbid();
        var expense = await db.Expenses.SingleOrDefaultAsync(e => e.OrganizationId == actor.OrganizationId
            && e.BranchId == branchId && e.Id == id, ct);
        if (expense is null)
            return Results.NotFound();
        if (expense.VoidedAt is null)
        {
            var now = clock.GetUtcNow();
            expense.VoidedAt = now;
            expense.VoidedBy = actor.Id;
            BusinessEndpoints.Audit(db, actor, id, "expense.voided", now);
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(await ExpenseOf(db, actor, id, ct));
    }

    private static async Task<ExpenseInfo?> ExpenseOf(MarketDb db, Actor actor, Guid id, CancellationToken ct)
    {
        var expense = await db.Expenses.AsNoTracking().SingleOrDefaultAsync(e => e.OrganizationId == actor.OrganizationId
            && e.Id == id, ct);
        if (expense is null)
            return null;
        var creator = await db.Users.AsNoTracking().Where(u => u.OrganizationId == actor.OrganizationId && u.Id == expense.CreatedBy)
            .Select(u => u.Name).SingleAsync(ct);
        return ExpenseInfoOf(expense, creator);
    }

    private static ExpenseInfo ExpenseInfoOf(Expense e, string creator) => new(e.Id, Display(DocumentKind.Expense, e.Number),
        e.BranchId, e.BusinessDate, e.Category, e.Amount, e.Mode, e.Note, creator, e.CreatedAt, e.VoidedAt != null);

    // ----- Wastage -----

    /// <summary>Owners and managers write off spoiled, damaged or lost stock at FIFO cost.</summary>
    private static async Task<IResult> PostWastage(Guid branchId, PostWastage input, PostWastageValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        if (actor.Role == AccountRole.Staff)
            return Results.Forbid();
        if (await Replay(db.StockAdjustments, actor, branchId, input.ClientRequestId, ct) is { } replayed)
            return replayed == Guid.Empty ? Duplicate() : Results.Ok(await AdjustmentDocumentOf(db, actor, replayed, ct));

        var productIds = input.Lines.Select(l => l.ProductId).Distinct().Order().ToArray();
        if (await db.Products.CountAsync(p => p.OrganizationId == actor.OrganizationId && productIds.Contains(p.Id), ct)
            != productIds.Length)
            return Invalid("lines", "One or more products are unavailable.");

        var now = clock.GetUtcNow();
        var date = await BusinessDate(db, actor, now, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var balances = await EnsureAndLockBalances(db, actor, branchId, productIds, ct);
        var shortages = input.Lines.Where(l => l.Quantity > balances[l.ProductId].Quantity)
            .Select(l => new { l.ProductId, Requested = l.Quantity, Available = balances[l.ProductId].Quantity }).ToList();
        if (shortages.Count > 0)
            return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Not enough stock.",
                extensions: new Dictionary<string, object?> { ["shortages"] = shortages });
        var layers = await OpenLayers(db, actor, branchId, productIds, ct);
        var number = await NextNumber(db, actor, branchId, DocumentKind.Adjustment, ct);
        var adjustmentId = Guid.CreateVersion7();
        var lines = new List<StockAdjustmentLine>();
        foreach (var (item, index) in input.Lines.Select((item, index) => (item, index)))
        {
            var balance = balances[item.ProductId];
            var system = balance.Quantity;
            var cost = Take(layers[item.ProductId], item.Quantity);
            balance.Quantity -= item.Quantity;
            balance.Value -= cost;
            db.StockMovements.Add(Movement(actor, branchId, adjustmentId, number, MovementKind.Adjustment, item.ProductId,
                -item.Quantity, -cost, balance.Quantity, date, now));
            lines.Add(new StockAdjustmentLine
            {
                OrganizationId = actor.OrganizationId, AdjustmentId = adjustmentId, LineNumber = index + 1,
                ProductId = item.ProductId, SystemQuantity = system, CountedQuantity = balance.Quantity,
                Difference = -item.Quantity, Value = -cost
            });
        }
        db.StockAdjustments.Add(new StockAdjustment
        {
            Id = adjustmentId, OrganizationId = actor.OrganizationId, BranchId = branchId, Number = number,
            ClientRequestId = input.ClientRequestId, Reason = input.Reason, BusinessDate = date,
            Value = lines.Sum(l => l.Value), Note = Optional(input.Note), CreatedBy = actor.Id, CreatedAt = now, Lines = lines
        });
        BusinessEndpoints.Audit(db, actor, adjustmentId, "stock.wasted", now);
        if (await SaveOrReplay(db, ct))
            return await AfterRace(db.StockAdjustments, db, actor, branchId, input.ClientRequestId, AdjustmentDocumentOf, ct);
        await transaction.CommitAsync(ct);
        return Results.Json(await AdjustmentDocumentOf(db, actor, adjustmentId, ct), statusCode: 201);
    }

    /// <summary>Stock counts and wastage of the branch, newest first. Values are null for staff.</summary>
    private static async Task<IResult> ListAdjustments(Guid branchId, int? before, HttpContext http, MarketDb db,
        CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var query = db.StockAdjustments.AsNoTracking()
            .Where(a => a.OrganizationId == actor.OrganizationId && a.BranchId == branchId);
        if (before is { } cursor)
            query = query.Where(a => a.Number < cursor);
        var cost = SeesCost(actor);
        var rows = await query.OrderByDescending(a => a.Number).Take(PageSize + 1)
            .Select(a => new
            {
                a.Id, a.Number, a.Reason, a.Value, a.Note, a.CreatedAt,
                Lines = a.Lines.OrderBy(l => l.LineNumber).Select(l => new
                {
                    l.Difference,
                    Product = db.Products.Where(p => p.OrganizationId == l.OrganizationId && p.Id == l.ProductId)
                        .Select(p => new { p.Name, p.Unit }).First()
                }).ToList()
            }).ToListAsync(ct);
        var items = rows.Take(PageSize).Select(a => new AdjustmentSummary(a.Id, Display(DocumentKind.Adjustment, a.Number),
            a.Reason, cost ? a.Value : null, a.Note, a.CreatedAt,
            a.Lines.Select(l => new AdjustmentItem(l.Product.Name, l.Product.Unit, l.Difference)).ToList())).ToList();
        return Results.Ok(new AdjustmentPage(items, rows.Count > PageSize ? rows[PageSize - 1].Number : null));
    }

    // ----- Daily closing -----

    private static async Task<IResult> GetClosing(Guid branchId, HttpContext http, MarketDb db, TimeProvider clock,
        CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var date = await BusinessDate(db, actor, clock.GetUtcNow(), ct);
        return Results.Ok(await ClosingOf(db, actor, branchId, date, ct));
    }

    private static async Task<IResult> PostClosing(Guid branchId, PostClosing input, PostClosingValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var now = clock.GetUtcNow();
        var date = await BusinessDate(db, actor, now, ct);
        var day = await CashDayOf(db, actor, branchId, date, ct);
        var closing = new DailyClosing
        {
            OrganizationId = actor.OrganizationId, BranchId = branchId, BusinessDate = date, OpeningCash = day.OpeningCash,
            CashSales = day.CashSales, CashCollections = day.CashCollections, CashPurchaseRefunds = day.CashPurchaseRefunds,
            CashSaleRefunds = day.CashSaleRefunds, CashPurchases = day.CashPurchases,
            CashSupplierPayments = day.CashSupplierPayments, CashExpenses = day.CashExpenses, ExpectedCash = day.Expected,
            CountedCash = input.CountedCash, Difference = input.CountedCash - day.Expected, TakenOut = input.TakenOut,
            Note = Optional(input.Note), ClosedBy = actor.Id, ClosedAt = now
        };
        db.DailyClosings.Add(closing);
        BusinessEndpoints.Audit(db, actor, closing.Id, "day.closed", now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "This day is already closed.");
        }
        return Results.Json(await ClosingOf(db, actor, branchId, date, ct), statusCode: 201);
    }

    private static async Task<ClosingInfo> ClosingOf(MarketDb db, Actor actor, Guid branchId, DateOnly date,
        CancellationToken ct)
    {
        var day = await CashDayOf(db, actor, branchId, date, ct);
        var closed = await db.DailyClosings.AsNoTracking()
            .Where(c => c.OrganizationId == actor.OrganizationId && c.BranchId == branchId && c.BusinessDate == date)
            .Select(c => new
            {
                Closing = c,
                By = db.Users.Where(u => u.OrganizationId == c.OrganizationId && u.Id == c.ClosedBy).Select(u => u.Name).First()
            }).SingleOrDefaultAsync(ct);
        var info = closed is null ? null : new ClosedDay(closed.Closing.ExpectedCash, closed.Closing.CountedCash,
            closed.Closing.Difference, closed.Closing.TakenOut, closed.Closing.CountedCash - closed.Closing.TakenOut,
            closed.Closing.Note, closed.By, closed.Closing.ClosedAt);
        return new ClosingInfo(date, day.OpeningCash, day.CashSales, day.CashCollections, day.CashPurchaseRefunds,
            day.CashSaleRefunds, day.CashPurchases, day.CashSupplierPayments, day.CashExpenses, day.Expected, info,
            info is not null && info.ExpectedCash != day.Expected);
    }

    /// <summary>
    /// Opening cash is what the last earlier closing left in the drawer. Purchase transport and loading charges are
    /// taken as paid in cash, together with cash expenses.
    /// </summary>
    private static async Task<CashDay> CashDayOf(MarketDb db, Actor actor, Guid branchId, DateOnly date, CancellationToken ct)
    {
        var org = actor.OrganizationId;
        var opening = await db.DailyClosings.AsNoTracking()
            .Where(c => c.OrganizationId == org && c.BranchId == branchId && c.BusinessDate < date)
            .OrderByDescending(c => c.BusinessDate).Select(c => (decimal?)(c.CountedCash - c.TakenOut)).FirstOrDefaultAsync(ct) ?? 0;
        var sales = await db.Sales.AsNoTracking()
            .Where(s => s.OrganizationId == org && s.BranchId == branchId && s.BusinessDate == date)
            .SelectMany(s => s.Payments).Where(p => p.Mode == PaymentMode.Cash).SumAsync(p => p.Amount, ct);
        var purchases = await db.Purchases.AsNoTracking()
            .Where(p => p.OrganizationId == org && p.BranchId == branchId && p.BusinessDate == date)
            .SelectMany(p => p.Payments).Where(p => p.Mode == PaymentMode.Cash).SumAsync(p => p.Amount, ct);
        var transport = await db.Purchases.AsNoTracking()
            .Where(p => p.OrganizationId == org && p.BranchId == branchId && p.BusinessDate == date)
            .SumAsync(p => p.TransportCharges, ct);
        var refunds = await db.Returns.AsNoTracking()
            .Where(r => r.OrganizationId == org && r.BranchId == branchId && r.BusinessDate == date)
            .SelectMany(r => r.Payments.Where(p => p.Mode == PaymentMode.Cash).Select(p => new { r.Kind, p.Amount }))
            .GroupBy(x => x.Kind).Select(g => new { Kind = g.Key, Total = g.Sum(x => x.Amount) }).ToListAsync(ct);
        var settlements = await db.Settlements.AsNoTracking()
            .Where(s => s.OrganizationId == org && s.BranchId == branchId && s.BusinessDate == date)
            .SelectMany(s => s.Payments.Where(p => p.Mode == PaymentMode.Cash).Select(p => new { s.Kind, p.Amount }))
            .GroupBy(x => x.Kind).Select(g => new { Kind = g.Key, Total = g.Sum(x => x.Amount) }).ToListAsync(ct);
        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.OrganizationId == org && e.BranchId == branchId && e.BusinessDate == date
                && e.Mode == PaymentMode.Cash && e.VoidedAt == null).SumAsync(e => e.Amount, ct);
        return new CashDay(opening, sales,
            settlements.SingleOrDefault(s => s.Kind == PartyKind.Customer)?.Total ?? 0,
            refunds.SingleOrDefault(r => r.Kind == DocumentKind.PurchaseReturn)?.Total ?? 0,
            refunds.SingleOrDefault(r => r.Kind == DocumentKind.SaleReturn)?.Total ?? 0,
            purchases, settlements.SingleOrDefault(s => s.Kind == PartyKind.Supplier)?.Total ?? 0,
            expenses + transport);
    }
}
