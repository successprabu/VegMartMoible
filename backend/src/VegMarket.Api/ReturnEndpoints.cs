using Microsoft.EntityFrameworkCore;
using VegMarket.Application;
using VegMarket.Domain;
using VegMarket.Persistence;

namespace VegMarket.Api;

/// <summary>Sale and purchase returns, stock adjustments (physical verification) and branch prices and minimum stock.</summary>
internal static partial class TradeEndpoints
{
    private static void MapReturnsAndStock(RouteGroupBuilder branch)
    {
        branch.MapPost("/sales/{id:guid}/returns",
            (Guid branchId, Guid id, PostReturn input, PostReturnValidator validator, HttpContext http, MarketDb db,
                TimeProvider clock, CancellationToken ct) =>
                PostReturn(DocumentKind.SaleReturn, branchId, id, input, validator, http, db, clock, ct)).WithTags("Returns");
        branch.MapPost("/purchases/{id:guid}/returns",
            (Guid branchId, Guid id, PostReturn input, PostReturnValidator validator, HttpContext http, MarketDb db,
                TimeProvider clock, CancellationToken ct) =>
                PostReturn(DocumentKind.PurchaseReturn, branchId, id, input, validator, http, db, clock, ct)).WithTags("Returns");
        branch.MapGet("/returns", ListReturns).WithTags("Returns");
        branch.MapGet("/returns/{id:guid}", GetReturn).WithTags("Returns");
        branch.MapPost("/stock-adjustments", PostAdjustment).WithTags("Stock");
        branch.MapPut("/products/{productId:guid}/settings", SaveBranchProduct).WithTags("Stock");
    }

    private sealed record SourceLine(Guid Id, int LineNumber, Guid ProductId, decimal Quantity, decimal Rate,
        decimal Amount, decimal Cost);

    // ----- Returns -----

    private static async Task<IResult> PostReturn(DocumentKind kind, Guid branchId, Guid sourceId, PostReturn input,
        PostReturnValidator validator, HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        if (await Replay(db.Returns, actor, branchId, input.ClientRequestId, ct) is { } replayed)
            return replayed == Guid.Empty ? Duplicate() : Results.Ok(await ReturnDocumentOf(db, actor, replayed, ct));

        var sale = kind == DocumentKind.SaleReturn;
        var now = clock.GetUtcNow();
        var date = await BusinessDate(db, actor, now, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Lock the original bill first so two returns of the same bill queue instead of returning a line twice.
        var locked = sale
            ? await db.Database.SqlQuery<Guid>($"""
                SELECT "Id" AS "Value" FROM "Sales"
                WHERE "OrganizationId" = {actor.OrganizationId} AND "BranchId" = {branchId} AND "Id" = {sourceId} FOR UPDATE
                """).ToListAsync(ct)
            : await db.Database.SqlQuery<Guid>($"""
                SELECT "Id" AS "Value" FROM "Purchases"
                WHERE "OrganizationId" = {actor.OrganizationId} AND "BranchId" = {branchId} AND "Id" = {sourceId} FOR UPDATE
                """).ToListAsync(ct);
        if (locked.Count == 0)
            return Results.NotFound();

        Guid? partyId;
        decimal billBalance;
        List<SourceLine> sourceLines;
        if (sale)
        {
            var bill = await db.Sales.AsNoTracking().Include(s => s.Lines)
                .SingleAsync(s => s.OrganizationId == actor.OrganizationId && s.Id == sourceId, ct);
            (partyId, billBalance) = (bill.CustomerId, bill.Balance);
            sourceLines = bill.Lines.Select(l => new SourceLine(l.Id, l.LineNumber, l.ProductId, l.Quantity, l.Rate,
                l.Amount, l.Cost)).ToList();
        }
        else
        {
            var bill = await db.Purchases.AsNoTracking().Include(p => p.Lines)
                .SingleAsync(p => p.OrganizationId == actor.OrganizationId && p.Id == sourceId, ct);
            (partyId, billBalance) = (bill.SupplierId, bill.Balance);
            sourceLines = bill.Lines.Select(l => new SourceLine(l.Id, l.LineNumber, l.ProductId, l.Quantity, l.Rate,
                l.Amount, l.Amount)).ToList();
        }

        var earlier = db.Returns.Where(r => r.OrganizationId == actor.OrganizationId
            && (sale ? r.SaleId == sourceId : r.PurchaseId == sourceId));
        var earlierCredit = await earlier.SumAsync(r => r.Credit, ct);
        var returned = await earlier.SelectMany(r => r.Lines)
            .GroupBy(l => l.SourceLineId)
            .Select(g => new { Line = g.Key, Quantity = g.Sum(l => l.Quantity), Amount = g.Sum(l => l.Amount), Cost = g.Sum(l => l.Cost) })
            .ToDictionaryAsync(x => x.Line, ct);

        var returnId = Guid.CreateVersion7();
        var lines = new List<TradeReturnLine>();
        var tooMuch = new List<object>();
        foreach (var (item, index) in input.Lines.Select((item, index) => (item, index)))
        {
            var source = sourceLines.SingleOrDefault(l => l.LineNumber == item.LineNumber);
            if (source is null)
                return Invalid("lines", $"Line {item.LineNumber} is not on this bill.");
            var before = returned.GetValueOrDefault(source.Id);
            var returnable = source.Quantity - (before?.Quantity ?? 0);
            if (item.Quantity > returnable)
            {
                tooMuch.Add(new { item.LineNumber, source.ProductId, Returnable = returnable });
                continue;
            }
            lines.Add(new TradeReturnLine
            {
                OrganizationId = actor.OrganizationId, ReturnId = returnId, LineNumber = index + 1, SourceLineId = source.Id,
                ProductId = source.ProductId, Quantity = item.Quantity, Rate = source.Rate,
                Amount = ReturnMath.Share(source.Amount, source.Quantity, before?.Quantity ?? 0, before?.Amount ?? 0, item.Quantity),
                // A purchase return's cost comes from the stock layers below.
                Cost = sale ? ReturnMath.Share(source.Cost, source.Quantity, before?.Quantity ?? 0, before?.Cost ?? 0, item.Quantity) : 0
            });
        }
        if (tooMuch.Count > 0)
            return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "More than is left to return.",
                extensions: new Dictionary<string, object?> { ["lines"] = tooMuch });

        var total = lines.Sum(l => l.Amount);
        var refunded = input.Payments.Sum(p => p.Amount);
        if (refunded > total)
            return Invalid("payments", "The amount paid back cannot exceed the return total.");
        var settled = await db.SettlementAllocations.Where(a => a.OrganizationId == actor.OrganizationId
            && (sale ? a.SaleId == sourceId : a.PurchaseId == sourceId)).SumAsync(a => a.Amount, ct);
        var owed = billBalance - earlierCredit - settled;
        if (total - refunded > owed)
            return Invalid("payments", owed > 0
                ? $"Only {owed:0.00} is still owed on this bill. Pay back at least {total - owed:0.00}."
                : "Nothing is owed on this bill, so pay back the full return total.");

        var productIds = lines.Select(l => l.ProductId).Distinct().Order().ToArray();
        var balances = await EnsureAndLockBalances(db, actor, branchId, productIds, ct);
        var number = await NextNumber(db, actor, branchId, kind, ct);
        if (sale)
        {
            foreach (var line in lines)
            {
                // Goods come back at the cost they left with, as a new FIFO layer.
                var balance = balances[line.ProductId];
                balance.Quantity += line.Quantity;
                balance.Value += line.Cost;
                db.StockLayers.Add(new StockLayer
                {
                    OrganizationId = actor.OrganizationId, BranchId = branchId, ProductId = line.ProductId,
                    SourceLineId = line.Id, Quantity = line.Quantity, RemainingQuantity = line.Quantity,
                    RemainingValue = line.Cost, CreatedAt = now
                });
                db.StockMovements.Add(Movement(actor, branchId, returnId, number, MovementKind.SaleReturn, line.ProductId,
                    line.Quantity, line.Cost, balance.Quantity, date, now));
            }
        }
        else
        {
            var shortages = lines.GroupBy(l => l.ProductId)
                .Select(g => new { ProductId = g.Key, Requested = g.Sum(l => l.Quantity), Available = balances[g.Key].Quantity })
                .Where(x => x.Requested > x.Available).ToList();
            if (shortages.Count > 0)
                return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Not enough stock.",
                    extensions: new Dictionary<string, object?> { ["shortages"] = shortages });
            var layers = await OpenLayers(db, actor, branchId, productIds, ct);
            foreach (var line in lines)
            {
                // Take the purchase's own batch first, then the oldest stock.
                var ordered = layers[line.ProductId].Where(l => l.SourceLineId == line.SourceLineId)
                    .Concat(layers[line.ProductId].Where(l => l.SourceLineId != line.SourceLineId));
                line.Cost = Take(ordered, line.Quantity);
                var balance = balances[line.ProductId];
                balance.Quantity -= line.Quantity;
                balance.Value -= line.Cost;
                db.StockMovements.Add(Movement(actor, branchId, returnId, number, MovementKind.PurchaseReturn,
                    line.ProductId, -line.Quantity, -line.Cost, balance.Quantity, date, now));
            }
        }

        var document = new TradeReturn
        {
            Id = returnId, OrganizationId = actor.OrganizationId, BranchId = branchId, Kind = kind, Number = number,
            ClientRequestId = input.ClientRequestId, SaleId = sale ? sourceId : null, PurchaseId = sale ? null : sourceId,
            PartyId = partyId, BusinessDate = date, Total = total, Refunded = refunded, Credit = total - refunded,
            Cost = lines.Sum(l => l.Cost), Note = Optional(input.Note), CreatedBy = actor.Id, CreatedAt = now,
            Lines = lines,
            Payments = input.Payments.Select(p => new TradeReturnPayment { Mode = p.Mode, Amount = p.Amount }).ToList()
        };
        db.Returns.Add(document);
        BusinessEndpoints.Audit(db, actor, returnId, sale ? "sale-return.posted" : "purchase-return.posted", now);
        if (await SaveOrReplay(db, ct))
            return await AfterRace(db.Returns, db, actor, branchId, input.ClientRequestId, ReturnDocumentOf, ct);
        await transaction.CommitAsync(ct);
        return Results.Json(await ReturnDocumentOf(db, actor, returnId, ct), statusCode: 201);
    }

    private static async Task<IResult> ListReturns(Guid branchId, DocumentKind kind, int? before, HttpContext http,
        MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (kind is not (DocumentKind.SaleReturn or DocumentKind.PurchaseReturn))
            return Results.BadRequest();
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var query = db.Returns.AsNoTracking()
            .Where(r => r.OrganizationId == actor.OrganizationId && r.BranchId == branchId && r.Kind == kind);
        if (before is { } cursor)
            query = query.Where(r => r.Number < cursor);
        var rows = await query.OrderByDescending(r => r.Number).Take(PageSize + 1)
            .Select(r => new
            {
                r.Id, r.Number, r.Total, r.Refunded, r.Credit, r.CreatedAt, Items = r.Lines.Count,
                Source = r.SaleId != null
                    ? db.Sales.Where(s => s.OrganizationId == r.OrganizationId && s.Id == r.SaleId).Select(s => s.Number).First()
                    : db.Purchases.Where(p => p.OrganizationId == r.OrganizationId && p.Id == r.PurchaseId).Select(p => p.Number).First(),
                Party = db.Parties.Where(p => p.OrganizationId == r.OrganizationId && p.Id == r.PartyId)
                    .Select(p => p.Name).FirstOrDefault()
            }).ToListAsync(ct);
        var source = kind == DocumentKind.SaleReturn ? DocumentKind.Sale : DocumentKind.Purchase;
        var items = rows.Take(PageSize).Select(r => new ReturnSummary(r.Id, Display(kind, r.Number), kind,
            Display(source, r.Source), r.Party, r.Total, r.Refunded, r.Credit, r.Items, r.CreatedAt)).ToList();
        return Results.Ok(new ReturnPage(items, rows.Count > PageSize ? rows[PageSize - 1].Number : null));
    }

    private static async Task<IResult> GetReturn(Guid branchId, Guid id, HttpContext http, MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var document = await ReturnDocumentOf(db, actor, id, ct);
        return document is null || document.BranchId != branchId ? Results.NotFound() : Results.Ok(document);
    }

    private static async Task<ReturnDocument?> ReturnDocumentOf(MarketDb db, Actor actor, Guid id, CancellationToken ct)
    {
        var document = await db.Returns.AsNoTracking().AsSplitQuery().Include(r => r.Lines).Include(r => r.Payments)
            .SingleOrDefaultAsync(r => r.OrganizationId == actor.OrganizationId && r.Id == id, ct);
        if (document is null)
            return null;
        var sale = document.Kind == DocumentKind.SaleReturn;
        var sourceId = (sale ? document.SaleId : document.PurchaseId)!.Value;
        var sourceNumber = sale
            ? await db.Sales.Where(s => s.OrganizationId == actor.OrganizationId && s.Id == sourceId).Select(s => s.Number).SingleAsync(ct)
            : await db.Purchases.Where(p => p.OrganizationId == actor.OrganizationId && p.Id == sourceId).Select(p => p.Number).SingleAsync(ct);
        var (products, party, creator) = await Names(db, actor, document.Lines.Select(l => l.ProductId), document.PartyId,
            document.CreatedBy, ct);
        var cost = SeesCost(actor);
        return new ReturnDocument(document.Id, Display(document.Kind, document.Number), document.Kind, document.BranchId,
            sourceId, Display(sale ? DocumentKind.Sale : DocumentKind.Purchase, sourceNumber), document.PartyId, party,
            document.BusinessDate, document.Total, document.Refunded, document.Credit, cost ? document.Cost : null,
            document.Note, creator, document.CreatedAt,
            document.Lines.OrderBy(l => l.LineNumber).Select(l => new TradeLineInfo(l.ProductId, products[l.ProductId].Code,
                products[l.ProductId].Name, products[l.ProductId].Unit, l.Quantity, l.Rate, 0, l.Amount,
                cost ? l.Cost : null, l.LineNumber)).ToList(),
            document.Payments.OrderBy(p => p.Mode).Select(p => new PaymentInfo(p.Mode, p.Amount)).ToList());
    }

    /// <summary>The returns of one bill: quantity returned per bill line, and a summary of each return.</summary>
    private static async Task<(Dictionary<Guid, (decimal Quantity, decimal Amount)> Returned, List<ReturnSummary> Summaries)> ReturnsOf(MarketDb db,
        Actor actor, Guid? saleId, Guid? purchaseId, string sourceNumber, string? partyName, CancellationToken ct)
    {
        var rows = await db.Returns.AsNoTracking()
            .Where(r => r.OrganizationId == actor.OrganizationId
                && (saleId != null ? r.SaleId == saleId : r.PurchaseId == purchaseId))
            .OrderBy(r => r.Number)
            .Select(r => new
            {
                r.Id, r.Number, r.Kind, r.Total, r.Refunded, r.Credit, r.CreatedAt,
                Lines = r.Lines.Select(l => new { l.SourceLineId, l.Quantity, l.Amount }).ToList()
            }).ToListAsync(ct);
        var returned = rows.SelectMany(r => r.Lines).GroupBy(l => l.SourceLineId)
            .ToDictionary(g => g.Key, g => (g.Sum(l => l.Quantity), g.Sum(l => l.Amount)));
        return (returned, rows.Select(r => new ReturnSummary(r.Id, Display(r.Kind, r.Number), r.Kind, sourceNumber,
            partyName, r.Total, r.Refunded, r.Credit, r.Lines.Count, r.CreatedAt)).ToList());
    }

    // ----- Stock adjustments -----

    private static async Task<IResult> PostAdjustment(Guid branchId, PostAdjustment input, PostAdjustmentValidator validator,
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
        var layers = await OpenLayers(db, actor, branchId, productIds, ct);
        var number = await NextNumber(db, actor, branchId, DocumentKind.Adjustment, ct);
        var adjustmentId = Guid.CreateVersion7();
        var lines = new List<StockAdjustmentLine>();
        foreach (var (item, index) in input.Lines.Select((item, index) => (item, index)))
        {
            var balance = balances[item.ProductId];
            var system = balance.Quantity;
            var difference = item.Counted - system;
            var value = 0m;
            var lineId = Guid.CreateVersion7();
            if (difference < 0)
                value = -Take(layers[item.ProductId], -difference);
            else if (difference > 0)
            {
                // Found stock is valued at the branch's average cost, or the last purchase cost when none is on hand.
                var unitCost = balance.Quantity > 0
                    ? balance.Value / balance.Quantity
                    : await db.PurchaseLines.AsNoTracking()
                        .Where(l => l.OrganizationId == actor.OrganizationId && l.ProductId == item.ProductId
                            && db.Purchases.Any(p => p.OrganizationId == l.OrganizationId && p.Id == l.PurchaseId && p.BranchId == branchId))
                        .OrderByDescending(l => l.Id).Select(l => (decimal?)(l.Amount / l.Quantity)).FirstOrDefaultAsync(ct) ?? 0;
                value = Money.Round(difference * unitCost);
                db.StockLayers.Add(new StockLayer
                {
                    OrganizationId = actor.OrganizationId, BranchId = branchId, ProductId = item.ProductId,
                    SourceLineId = lineId, Quantity = difference, RemainingQuantity = difference, RemainingValue = value,
                    CreatedAt = now
                });
            }
            balance.Quantity = item.Counted;
            balance.Value += value;
            if (difference != 0)
                db.StockMovements.Add(Movement(actor, branchId, adjustmentId, number, MovementKind.Adjustment,
                    item.ProductId, difference, value, balance.Quantity, date, now));
            lines.Add(new StockAdjustmentLine
            {
                Id = lineId, OrganizationId = actor.OrganizationId, AdjustmentId = adjustmentId, LineNumber = index + 1,
                ProductId = item.ProductId, SystemQuantity = system, CountedQuantity = item.Counted,
                Difference = difference, Value = value
            });
        }
        db.StockAdjustments.Add(new StockAdjustment
        {
            Id = adjustmentId, OrganizationId = actor.OrganizationId, BranchId = branchId, Number = number,
            ClientRequestId = input.ClientRequestId, Reason = input.Reason, BusinessDate = date,
            Value = lines.Sum(l => l.Value), Note = Optional(input.Note), CreatedBy = actor.Id, CreatedAt = now,
            Lines = lines
        });
        BusinessEndpoints.Audit(db, actor, adjustmentId, "stock.adjusted", now);
        if (await SaveOrReplay(db, ct))
            return await AfterRace(db.StockAdjustments, db, actor, branchId, input.ClientRequestId, AdjustmentDocumentOf, ct);
        await transaction.CommitAsync(ct);
        return Results.Json(await AdjustmentDocumentOf(db, actor, adjustmentId, ct), statusCode: 201);
    }

    private static async Task<AdjustmentDocument?> AdjustmentDocumentOf(MarketDb db, Actor actor, Guid id,
        CancellationToken ct)
    {
        var adjustment = await db.StockAdjustments.AsNoTracking().Include(a => a.Lines)
            .SingleOrDefaultAsync(a => a.OrganizationId == actor.OrganizationId && a.Id == id, ct);
        if (adjustment is null)
            return null;
        var (products, _, creator) = await Names(db, actor, adjustment.Lines.Select(l => l.ProductId), null,
            adjustment.CreatedBy, ct);
        return new AdjustmentDocument(adjustment.Id, Display(DocumentKind.Adjustment, adjustment.Number),
            adjustment.BranchId, adjustment.Reason, adjustment.BusinessDate, adjustment.Value, adjustment.Note, creator,
            adjustment.CreatedAt,
            adjustment.Lines.OrderBy(l => l.LineNumber).Select(l => new AdjustmentLineInfo(l.ProductId,
                products[l.ProductId].Code, products[l.ProductId].Name, products[l.ProductId].Unit, l.SystemQuantity,
                l.CountedQuantity, l.Difference, l.Value)).ToList());
    }

    // ----- Branch prices and minimum stock -----

    private static async Task<IResult> SaveBranchProduct(Guid branchId, Guid productId, SaveBranchProduct input,
        SaveBranchProductValidator validator, HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        if (actor.Role == AccountRole.Staff)
            return Results.Forbid();
        if (!await db.Products.AnyAsync(p => p.OrganizationId == actor.OrganizationId && p.Id == productId, ct))
            return Results.NotFound();
        var now = clock.GetUtcNow();
        var row = await db.BranchProducts.SingleOrDefaultAsync(o => o.OrganizationId == actor.OrganizationId
            && o.BranchId == branchId && o.ProductId == productId, ct);
        if (input is { RetailPrice: null, WholesalePrice: null, MinimumStock: null })
        {
            if (row is not null)
                db.BranchProducts.Remove(row);
        }
        else
        {
            if (row is null)
            {
                row = new BranchProduct { OrganizationId = actor.OrganizationId, BranchId = branchId, ProductId = productId };
                db.BranchProducts.Add(row);
            }
            row.RetailPrice = input.RetailPrice;
            row.WholesalePrice = input.WholesalePrice;
            row.MinimumStock = input.MinimumStock;
            row.UpdatedBy = actor.Id;
            row.UpdatedAt = now;
        }
        BusinessEndpoints.Audit(db, actor, productId, "branch-product.updated", now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new BranchProductInfo(productId, input.RetailPrice, input.WholesalePrice, input.MinimumStock));
    }

    /// <summary>Active products of the branch whose quantity on hand is at or below their minimum stock.</summary>
    private static Task<int> LowStockCount(MarketDb db, Actor actor, Guid branchId, CancellationToken ct) =>
        (from o in db.BranchProducts.AsNoTracking()
         where o.OrganizationId == actor.OrganizationId && o.BranchId == branchId && o.MinimumStock != null
         join p in db.Products.AsNoTracking() on new { o.OrganizationId, Id = o.ProductId } equals new { p.OrganizationId, p.Id }
         where p.Active
         join b in db.StockBalances.AsNoTracking()
             on new { o.OrganizationId, o.BranchId, o.ProductId } equals new { b.OrganizationId, b.BranchId, b.ProductId } into joined
         from b in joined.DefaultIfEmpty()
         where (b == null ? 0m : b.Quantity) <= o.MinimumStock
         select o.ProductId).CountAsync(ct);

    // ----- FIFO helpers -----

    private static async Task<Dictionary<Guid, List<StockLayer>>> OpenLayers(MarketDb db, Actor actor, Guid branchId,
        Guid[] productIds, CancellationToken ct)
    {
        var open = (await db.StockLayers.Where(l => l.OrganizationId == actor.OrganizationId && l.BranchId == branchId
                && productIds.Contains(l.ProductId) && l.RemainingQuantity > 0)
            .OrderBy(l => l.CreatedAt).ThenBy(l => l.Id).ToListAsync(ct))
            .GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var id in productIds)
            open.TryAdd(id, []);
        return open;
    }

    /// <summary>Takes a quantity from layers in the order given and returns its cost. The caller has checked the balance.</summary>
    private static decimal Take(IEnumerable<StockLayer> layers, decimal quantity)
    {
        var cost = 0m;
        foreach (var layer in layers)
        {
            if (quantity == 0)
                break;
            if (layer.RemainingQuantity == 0)
                continue;
            var (taken, value) = layer.Take(quantity);
            quantity -= taken;
            cost += value;
        }
        if (quantity != 0)
            throw new InvalidOperationException("Stock layers do not cover the stock balance.");
        return cost;
    }
}
