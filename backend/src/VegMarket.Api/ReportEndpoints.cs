using Microsoft.EntityFrameworkCore;
using VegMarket.Application;
using VegMarket.Domain;
using VegMarket.Persistence;

namespace VegMarket.Api;

/// <summary>Dashboard and period reports for one branch or all of the account's branches.</summary>
internal static partial class TradeEndpoints
{
    private static void MapReports(RouteGroupBuilder api) =>
        api.MapGet("/reports/summary", Report).RequireAuthorization().WithTags("Reports");

    private sealed record DayRow(Guid BranchId, DateOnly Date, decimal Amount, decimal Other = 0, int Count = 0);

    private static async Task<IResult> Report(DateOnly? from, DateOnly? to, Guid? branchId, HttpContext http, MarketDb db,
        TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        var org = actor.OrganizationId;
        var today = await BusinessDate(db, actor, clock.GetUtcNow(), ct);
        var end = to ?? today;
        var start = from ?? end;
        if (start > end || end.DayNumber - start.DayNumber > 366)
            return Invalid("from", "Choose a period of up to a year.");
        var allowed = actor.IsOwner
            ? await db.Branches.AsNoTracking().Where(b => b.OrganizationId == org).Select(b => new { b.Id, b.Name }).ToListAsync(ct)
            : await db.UserBranches.AsNoTracking().Where(g => g.OrganizationId == org && g.UserId == actor.Id)
                .Join(db.Branches, g => new { g.OrganizationId, Id = g.BranchId }, b => new { b.OrganizationId, b.Id },
                    (g, b) => new { b.Id, b.Name }).ToListAsync(ct);
        if (branchId is { } only)
            allowed = allowed.Where(b => b.Id == only).ToList();
        if (allowed.Count == 0)
            return branchId is null ? Results.Forbid() : Results.NotFound();
        var ids = allowed.Select(b => b.Id).ToArray();

        var sales = await db.Sales.AsNoTracking()
            .Where(s => s.OrganizationId == org && ids.Contains(s.BranchId) && s.BusinessDate >= start && s.BusinessDate <= end)
            .GroupBy(s => new { s.BranchId, s.BusinessDate })
            .Select(g => new DayRow(g.Key.BranchId, g.Key.BusinessDate, g.Sum(s => s.Total), g.Sum(s => s.CostOfGoods), g.Count()))
            .ToListAsync(ct);
        var returns = await db.Returns.AsNoTracking()
            .Where(r => r.OrganizationId == org && ids.Contains(r.BranchId) && r.BusinessDate >= start && r.BusinessDate <= end)
            .GroupBy(r => new { r.BranchId, r.BusinessDate, r.Kind })
            .Select(g => new { g.Key.BranchId, g.Key.BusinessDate, g.Key.Kind, Total = g.Sum(r => r.Total), Cost = g.Sum(r => r.Cost) })
            .ToListAsync(ct);
        var purchases = await db.Purchases.AsNoTracking()
            .Where(p => p.OrganizationId == org && ids.Contains(p.BranchId) && p.BusinessDate >= start && p.BusinessDate <= end)
            .GroupBy(p => new { p.BranchId, p.BusinessDate })
            .Select(g => new DayRow(g.Key.BranchId, g.Key.BusinessDate, g.Sum(p => p.Total), g.Sum(p => p.TransportCharges), 0))
            .ToListAsync(ct);
        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.OrganizationId == org && ids.Contains(e.BranchId) && e.BusinessDate >= start && e.BusinessDate <= end
                && e.VoidedAt == null)
            .GroupBy(e => new { e.BranchId, e.BusinessDate })
            .Select(g => new DayRow(g.Key.BranchId, g.Key.BusinessDate, g.Sum(e => e.Amount), 0, 0)).ToListAsync(ct);
        var adjustments = await db.StockAdjustments.AsNoTracking()
            .Where(a => a.OrganizationId == org && ids.Contains(a.BranchId) && a.BusinessDate >= start && a.BusinessDate <= end)
            .GroupBy(a => new { a.BranchId, a.BusinessDate })
            .Select(g => new DayRow(g.Key.BranchId, g.Key.BusinessDate, -g.Sum(a => a.Value), 0, 0)).ToListAsync(ct);
        var transit = await db.StockTransfers.AsNoTracking()
            .Where(t => t.OrganizationId == org && ids.Contains(t.ToBranchId) && t.ReceiptDate >= start && t.ReceiptDate <= end)
            .Select(t => new DayRow(t.ToBranchId, t.ReceiptDate!.Value, t.Lines.Sum(l => l.Cost - l.ReceivedValue), 0, 0))
            .ToListAsync(ct);
        var settlements = await db.Settlements.AsNoTracking()
            .Where(s => s.OrganizationId == org && ids.Contains(s.BranchId) && s.BusinessDate >= start && s.BusinessDate <= end)
            .GroupBy(s => s.Kind).Select(g => new { Kind = g.Key, Total = g.Sum(s => s.Amount) }).ToListAsync(ct);
        var top = await db.SaleLines.AsNoTracking()
            .Where(l => l.OrganizationId == org && db.Sales.Any(s => s.OrganizationId == org && s.Id == l.SaleId
                && ids.Contains(s.BranchId) && s.BusinessDate >= start && s.BusinessDate <= end))
            .GroupBy(l => l.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(l => l.Quantity), Amount = g.Sum(l => l.Amount) })
            .OrderByDescending(x => x.Amount).Take(5).ToListAsync(ct);
        var topIds = top.Select(x => x.ProductId).ToArray();
        var topNames = await db.Products.AsNoTracking().Where(p => p.OrganizationId == org && topIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        // What is still owed on each branch's bills, net of returns and later payments.
        var receivable = await db.Sales.AsNoTracking().Where(s => s.OrganizationId == org && ids.Contains(s.BranchId) && s.Balance > 0)
            .GroupBy(s => s.BranchId).Select(g => new { BranchId = g.Key, Amount = g.Sum(s => s.Balance) }).ToListAsync(ct);
        var receivableOff = await db.Returns.AsNoTracking()
            .Where(r => r.OrganizationId == org && ids.Contains(r.BranchId) && r.Kind == DocumentKind.SaleReturn)
            .GroupBy(r => r.BranchId).Select(g => new { BranchId = g.Key, Amount = g.Sum(r => r.Credit) }).ToListAsync(ct);
        var collected = await db.SettlementAllocations.AsNoTracking().Where(a => a.OrganizationId == org && a.SaleId != null)
            .Join(db.Sales.Where(s => s.OrganizationId == org && ids.Contains(s.BranchId)),
                a => new { a.OrganizationId, Id = a.SaleId!.Value }, s => new { s.OrganizationId, s.Id }, (a, s) => new { s.BranchId, a.Amount })
            .GroupBy(x => x.BranchId).Select(g => new { BranchId = g.Key, Amount = g.Sum(x => x.Amount) }).ToListAsync(ct);
        var payable = await db.Purchases.AsNoTracking().Where(p => p.OrganizationId == org && ids.Contains(p.BranchId))
            .SumAsync(p => p.Balance, ct)
            - await db.Returns.AsNoTracking().Where(r => r.OrganizationId == org && ids.Contains(r.BranchId)
                && r.Kind == DocumentKind.PurchaseReturn).SumAsync(r => r.Credit, ct)
            - await db.SettlementAllocations.AsNoTracking().Where(a => a.OrganizationId == org && a.PurchaseId != null
                && db.Purchases.Any(p => p.OrganizationId == org && p.Id == a.PurchaseId && ids.Contains(p.BranchId)))
                .SumAsync(a => a.Amount, ct);
        var stock = await db.StockBalances.AsNoTracking().Where(b => b.OrganizationId == org && ids.Contains(b.BranchId))
            .GroupBy(b => b.BranchId).Select(g => new { BranchId = g.Key, Value = g.Sum(b => b.Value) }).ToListAsync(ct);

        var cost = SeesCost(actor);
        decimal Sum<T>(IEnumerable<T> rows, Func<T, decimal> value) => rows.Sum(value);
        (decimal NetSales, decimal Cogs, decimal Expenses, decimal Loss) Figures(Func<Guid, bool> branch, Func<DateOnly, bool> day)
        {
            var net = Sum(sales.Where(r => branch(r.BranchId) && day(r.Date)), r => r.Amount)
                - Sum(returns.Where(r => branch(r.BranchId) && day(r.BusinessDate) && r.Kind == DocumentKind.SaleReturn), r => r.Total);
            var cogs = Sum(sales.Where(r => branch(r.BranchId) && day(r.Date)), r => r.Other)
                - Sum(returns.Where(r => branch(r.BranchId) && day(r.BusinessDate) && r.Kind == DocumentKind.SaleReturn), r => r.Cost);
            var spent = Sum(expenses.Where(r => branch(r.BranchId) && day(r.Date)), r => r.Amount)
                + Sum(purchases.Where(r => branch(r.BranchId) && day(r.Date)), r => r.Other);
            var loss = Sum(adjustments.Concat(transit).Where(r => branch(r.BranchId) && day(r.Date)), r => r.Amount);
            return (net, cogs, spent, loss);
        }

        var all = Figures(_ => true, _ => true);
        var totals = new ReportTotals(sales.Sum(r => r.Count), Sum(sales, r => r.Amount),
            Sum(returns.Where(r => r.Kind == DocumentKind.SaleReturn), r => r.Total), all.NetSales,
            cost ? all.Cogs : null, cost ? all.NetSales - all.Cogs : null, all.Expenses, cost ? all.Loss : null,
            cost ? all.NetSales - all.Cogs - all.Expenses - all.Loss : null, Sum(purchases, r => r.Amount),
            Sum(returns.Where(r => r.Kind == DocumentKind.PurchaseReturn), r => r.Total),
            settlements.Where(s => s.Kind == PartyKind.Customer).Sum(s => s.Total),
            settlements.Where(s => s.Kind == PartyKind.Supplier).Sum(s => s.Total));
        var days = Enumerable.Range(0, end.DayNumber - start.DayNumber + 1).Select(start.AddDays).Select(date =>
        {
            var f = Figures(_ => true, d => d == date);
            return new ReportDay(date, f.NetSales, cost ? f.NetSales - f.Cogs : null, f.Expenses);
        }).ToList();
        decimal Owed(Guid id) => (receivable.SingleOrDefault(r => r.BranchId == id)?.Amount ?? 0)
            - (receivableOff.SingleOrDefault(r => r.BranchId == id)?.Amount ?? 0)
            - (collected.SingleOrDefault(r => r.BranchId == id)?.Amount ?? 0);
        var branches = allowed.Select(b =>
        {
            var f = Figures(id => id == b.Id, _ => true);
            return new ReportBranch(b.Id, b.Name, f.NetSales, cost ? f.NetSales - f.Cogs : null,
                cost ? f.NetSales - f.Cogs - f.Expenses - f.Loss : null, Owed(b.Id),
                cost ? stock.SingleOrDefault(s => s.BranchId == b.Id)?.Value ?? 0 : null);
        }).OrderByDescending(b => b.NetSales).ThenBy(b => b.Name).ToList();
        var products = top.Select(x => new ReportProduct(x.ProductId, topNames[x.ProductId].Name,
            topNames[x.ProductId].Unit.ToString(), x.Quantity, x.Amount)).ToList();
        return Results.Ok(new BusinessReport(start, end, branchId, totals, allowed.Sum(b => Owed(b.Id)), payable,
            cost ? stock.Sum(s => s.Value) : null, days, branches, products));
    }
}
