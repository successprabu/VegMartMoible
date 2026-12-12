using Microsoft.EntityFrameworkCore;
using VegMarket.Application;
using VegMarket.Domain;
using VegMarket.Persistence;

namespace VegMarket.Api;

/// <summary>Stock transfers between branches: request, dispatch (in transit) and receipt with shortages.</summary>
internal static partial class TradeEndpoints
{
    private static void MapTransfers(RouteGroupBuilder api, RouteGroupBuilder branch)
    {
        var transfers = api.MapGroup("/transfers").RequireAuthorization().WithTags("Stock transfers");
        transfers.MapPost("", PostTransfer);
        transfers.MapGet("/branches", TransferBranches);
        transfers.MapGet("/{id:guid}", GetTransfer);
        transfers.MapPost("/{id:guid}/dispatch", Dispatch);
        transfers.MapPost("/{id:guid}/receive", Receive);
        transfers.MapPost("/{id:guid}/cancel", CancelTransfer);
        branch.MapGet("/transfers", ListTransfers).WithTags("Stock transfers");
    }

    /// <summary>Every branch of the business by name, so any account can ask another branch for stock.</summary>
    private static async Task<IResult> TransferBranches(HttpContext http, MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await HasAnyBranch(db, actor, ct))
            return Results.Forbid();
        return Results.Ok(await db.Branches.AsNoTracking().Where(b => b.OrganizationId == actor.OrganizationId)
            .OrderBy(b => b.Name).Select(b => new BranchName(b.Id, b.Code, b.Name)).ToListAsync(ct));
    }

    private static async Task<IResult> PostTransfer(PostTransfer input, PostTransferValidator validator, HttpContext http,
        MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        var source = await CanUseBranch(db, actor, input.FromBranchId, ct);
        var destination = await CanUseBranch(db, actor, input.ToBranchId, ct);
        // Either side may ask; the other branch only has to exist in the business.
        if (!source && !destination)
            return Results.NotFound();
        if (!await db.Branches.AnyAsync(b => b.OrganizationId == actor.OrganizationId && b.Id == (source ? input.ToBranchId : input.FromBranchId), ct))
            return Invalid("toBranchId", "The other branch is unavailable.");
        if (input.DispatchNow && (!source || actor.Role == AccountRole.Staff))
            return Results.Forbid();
        var existing = await db.StockTransfers.AsNoTracking()
            .Where(t => t.OrganizationId == actor.OrganizationId && t.ClientRequestId == input.ClientRequestId)
            .Select(t => (Guid?)t.Id).SingleOrDefaultAsync(ct);
        if (existing is { } replayed)
            return Results.Ok(await TransferDocumentOf(db, actor, replayed, ct));

        var productIds = input.Lines.Select(l => l.ProductId).Distinct().Order().ToArray();
        if (!await ActiveProducts(db, actor, productIds, ct))
            return Invalid("lines", "One or more products are unavailable.");
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var transfer = new StockTransfer
        {
            OrganizationId = actor.OrganizationId, FromBranchId = input.FromBranchId, ToBranchId = input.ToBranchId,
            Number = await NextNumber(db, actor, input.FromBranchId, DocumentKind.Transfer, ct),
            ClientRequestId = input.ClientRequestId, Status = TransferStatus.Requested, Note = Optional(input.Note),
            RequestedBy = actor.Id, RequestedAt = now,
            Lines = input.Lines.Select((l, i) => new StockTransferLine
            {
                OrganizationId = actor.OrganizationId, LineNumber = i + 1, ProductId = l.ProductId, Requested = l.Quantity
            }).ToList()
        };
        db.StockTransfers.Add(transfer);
        BusinessEndpoints.Audit(db, actor, transfer.Id, "transfer.requested", now);
        if (input.DispatchNow)
        {
            var problem = await DispatchLines(db, actor, transfer,
                transfer.Lines.Select(l => new TransferQuantity(l.LineNumber, l.Requested)).ToArray(), now, ct);
            if (problem is not null)
                return problem;
        }
        if (await SaveOrReplay(db, ct))
        {
            await db.Database.RollbackTransactionAsync(ct);
            db.ChangeTracker.Clear();
            var id = await db.StockTransfers.AsNoTracking()
                .Where(t => t.OrganizationId == actor.OrganizationId && t.ClientRequestId == input.ClientRequestId)
                .Select(t => t.Id).SingleAsync(ct);
            return Results.Ok(await TransferDocumentOf(db, actor, id, ct));
        }
        await transaction.CommitAsync(ct);
        return Results.Json(await TransferDocumentOf(db, actor, transfer.Id, ct), statusCode: 201);
    }

    /// <summary>Locks the transfer so two devices cannot dispatch or receive it twice.</summary>
    private static async Task<StockTransfer?> LockTransfer(MarketDb db, Actor actor, Guid id, CancellationToken ct) =>
        (await db.StockTransfers.FromSql($"""
            SELECT * FROM "StockTransfers" WHERE "OrganizationId" = {actor.OrganizationId} AND "Id" = {id} FOR UPDATE
            """).Include(t => t.Lines).ToListAsync(ct)).SingleOrDefault();

    private static async Task<IResult> Dispatch(Guid id, TransferStep input, TransferStepValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var transfer = await LockTransfer(db, actor, id, ct);
        if (transfer is null || !await CanUseBranch(db, actor, transfer.FromBranchId, ct))
            return Results.NotFound();
        if (actor.Role == AccountRole.Staff)
            return Results.Forbid();
        if (transfer.Status == TransferStatus.Dispatched)
            return Results.Ok(await TransferDocumentOf(db, actor, id, ct));
        if (transfer.Status != TransferStatus.Requested)
            return StatusConflict(transfer.Status);
        var now = clock.GetUtcNow();
        if (await DispatchLines(db, actor, transfer, input.Lines, now, ct) is { } problem)
            return problem;
        BusinessEndpoints.Audit(db, actor, transfer.Id, "transfer.dispatched", now);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(await TransferDocumentOf(db, actor, id, ct));
    }

    /// <summary>Takes the dispatched quantities out of the source branch at FIFO cost. Inside the caller's transaction.</summary>
    private static async Task<IResult?> DispatchLines(MarketDb db, Actor actor, StockTransfer transfer,
        TransferQuantity[] quantities, DateTimeOffset now, CancellationToken ct)
    {
        if (quantities.Any(q => transfer.Lines.All(l => l.LineNumber != q.LineNumber)))
            return Invalid("lines", "A line is not on this transfer.");
        var sent = transfer.Lines.ToDictionary(l => l.LineNumber,
            l => quantities.SingleOrDefault(q => q.LineNumber == l.LineNumber)?.Quantity ?? 0);
        if (sent.Values.All(q => q == 0))
            return Invalid("lines", "Send at least one item.");
        var productIds = transfer.Lines.Where(l => sent[l.LineNumber] > 0).Select(l => l.ProductId).Distinct().Order().ToArray();
        var date = await BusinessDate(db, actor, now, ct);
        var balances = await EnsureAndLockBalances(db, actor, transfer.FromBranchId, productIds, ct);
        var shortages = transfer.Lines.Where(l => sent[l.LineNumber] > balances.GetValueOrDefault(l.ProductId)?.Quantity)
            .Select(l => new { l.ProductId, Requested = sent[l.LineNumber], Available = balances[l.ProductId].Quantity }).ToList();
        if (shortages.Count > 0)
            return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Not enough stock.",
                extensions: new Dictionary<string, object?> { ["shortages"] = shortages });
        var layers = await OpenLayers(db, actor, transfer.FromBranchId, productIds, ct);
        foreach (var line in transfer.Lines)
        {
            var quantity = sent[line.LineNumber];
            line.Dispatched = quantity;
            if (quantity == 0)
                continue;
            line.Cost = Take(layers[line.ProductId], quantity);
            var balance = balances[line.ProductId];
            balance.Quantity -= quantity;
            balance.Value -= line.Cost;
            db.StockMovements.Add(Movement(actor, transfer.FromBranchId, transfer.Id, transfer.Number,
                MovementKind.TransferOut, line.ProductId, -quantity, -line.Cost, balance.Quantity, date, now));
        }
        transfer.Status = TransferStatus.Dispatched;
        transfer.DispatchedBy = actor.Id;
        transfer.DispatchedAt = now;
        transfer.DispatchDate = date;
        return null;
    }

    private static async Task<IResult> Receive(Guid id, TransferStep input, TransferStepValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var transfer = await LockTransfer(db, actor, id, ct);
        if (transfer is null || !await CanUseBranch(db, actor, transfer.ToBranchId, ct))
            return Results.NotFound();
        if (transfer.Status == TransferStatus.Received)
            return Results.Ok(await TransferDocumentOf(db, actor, id, ct));
        if (transfer.Status != TransferStatus.Dispatched)
            return StatusConflict(transfer.Status);
        if (input.Lines.Any(q => transfer.Lines.All(l => l.LineNumber != q.LineNumber)))
            return Invalid("lines", "A line is not on this transfer.");
        var got = transfer.Lines.ToDictionary(l => l.LineNumber,
            l => input.Lines.SingleOrDefault(q => q.LineNumber == l.LineNumber)?.Quantity ?? 0);
        if (transfer.Lines.Any(l => got[l.LineNumber] > l.Dispatched))
            return Invalid("lines", "You cannot receive more than was sent.");

        var now = clock.GetUtcNow();
        var date = await BusinessDate(db, actor, now, ct);
        var productIds = transfer.Lines.Where(l => got[l.LineNumber] > 0).Select(l => l.ProductId).Distinct().Order().ToArray();
        var balances = await EnsureAndLockBalances(db, actor, transfer.ToBranchId, productIds, ct);
        foreach (var line in transfer.Lines)
        {
            var quantity = got[line.LineNumber];
            line.Received = quantity;
            line.ReceivedValue = quantity == line.Dispatched ? line.Cost
                : line.Dispatched > 0 ? Math.Min(line.Cost, Money.Round(line.Cost * quantity / line.Dispatched.Value)) : 0;
            if (quantity == 0)
                continue;
            var balance = balances[line.ProductId];
            balance.Quantity += quantity;
            balance.Value += line.ReceivedValue;
            db.StockLayers.Add(new StockLayer
            {
                OrganizationId = actor.OrganizationId, BranchId = transfer.ToBranchId, ProductId = line.ProductId,
                SourceLineId = line.Id, Quantity = quantity, RemainingQuantity = quantity,
                RemainingValue = line.ReceivedValue, CreatedAt = now
            });
            db.StockMovements.Add(Movement(actor, transfer.ToBranchId, transfer.Id, transfer.Number,
                MovementKind.TransferIn, line.ProductId, quantity, line.ReceivedValue, balance.Quantity, date, now));
        }
        transfer.Status = TransferStatus.Received;
        transfer.ReceivedBy = actor.Id;
        transfer.ReceivedAt = now;
        transfer.ReceiptDate = date;
        transfer.ReceiptNote = Optional(input.Note);
        BusinessEndpoints.Audit(db, actor, transfer.Id, "transfer.received", now);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(await TransferDocumentOf(db, actor, id, ct));
    }

    private static async Task<IResult> CancelTransfer(Guid id, HttpContext http, MarketDb db, TimeProvider clock,
        CancellationToken ct)
    {
        var actor = Actor.From(http);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var transfer = await LockTransfer(db, actor, id, ct);
        if (transfer is null || !(await CanUseBranch(db, actor, transfer.FromBranchId, ct)
            || await CanUseBranch(db, actor, transfer.ToBranchId, ct)))
            return Results.NotFound();
        if (transfer.Status == TransferStatus.Cancelled)
            return Results.Ok(await TransferDocumentOf(db, actor, id, ct));
        if (transfer.Status != TransferStatus.Requested)
            return StatusConflict(transfer.Status);
        if (actor.Role == AccountRole.Staff && transfer.RequestedBy != actor.Id)
            return Results.Forbid();
        var now = clock.GetUtcNow();
        transfer.Status = TransferStatus.Cancelled;
        transfer.CancelledBy = actor.Id;
        transfer.CancelledAt = now;
        BusinessEndpoints.Audit(db, actor, transfer.Id, "transfer.cancelled", now);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(await TransferDocumentOf(db, actor, id, ct));
    }

    private static IResult StatusConflict(TransferStatus status) => Results.Problem(
        statusCode: StatusCodes.Status409Conflict, title: $"This transfer is already {status.ToString().ToLowerInvariant()}.");

    private static async Task<IResult> GetTransfer(Guid id, HttpContext http, MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        var document = await TransferDocumentOf(db, actor, id, ct);
        if (document is null || !(await CanUseBranch(db, actor, document.FromBranchId, ct)
            || await CanUseBranch(db, actor, document.ToBranchId, ct)))
            return Results.NotFound();
        return Results.Ok(document);
    }

    /// <summary>Transfers into or out of a branch, newest first; `open` keeps only those still to be sent or received.</summary>
    private static async Task<IResult> ListTransfers(Guid branchId, bool? open, DateTimeOffset? before, HttpContext http,
        MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanUseBranch(db, actor, branchId, ct))
            return Results.NotFound();
        var query = db.StockTransfers.AsNoTracking().Where(t => t.OrganizationId == actor.OrganizationId
            && (t.FromBranchId == branchId || t.ToBranchId == branchId));
        if (open == true)
            query = query.Where(t => t.Status == TransferStatus.Requested || t.Status == TransferStatus.Dispatched);
        if (before is { } cursor)
            query = query.Where(t => t.RequestedAt < cursor);
        var cost = SeesCost(actor);
        var rows = await query.OrderByDescending(t => t.RequestedAt).Take(PageSize + 1)
            .Select(t => new
            {
                t.Id, t.Number, t.Status, t.FromBranchId, t.ToBranchId, t.RequestedAt, Items = t.Lines.Count,
                Value = t.Lines.Sum(l => l.Cost),
                From = db.Branches.Where(b => b.OrganizationId == t.OrganizationId && b.Id == t.FromBranchId).Select(b => b.Name).First(),
                To = db.Branches.Where(b => b.OrganizationId == t.OrganizationId && b.Id == t.ToBranchId).Select(b => b.Name).First()
            }).ToListAsync(ct);
        var items = rows.Take(PageSize).Select(t => new TransferSummary(t.Id, Display(DocumentKind.Transfer, t.Number),
            t.Status, t.FromBranchId, t.From, t.ToBranchId, t.To, t.Items,
            cost && t.Status is TransferStatus.Dispatched or TransferStatus.Received ? t.Value : null, t.RequestedAt)).ToList();
        return Results.Ok(new TransferPage(items, rows.Count > PageSize ? rows[PageSize - 1].RequestedAt : null));
    }

    private static async Task<TransferDocument?> TransferDocumentOf(MarketDb db, Actor actor, Guid id, CancellationToken ct)
    {
        var transfer = await db.StockTransfers.AsNoTracking().Include(t => t.Lines)
            .SingleOrDefaultAsync(t => t.OrganizationId == actor.OrganizationId && t.Id == id, ct);
        if (transfer is null)
            return null;
        var (products, _, _) = await Names(db, actor, transfer.Lines.Select(l => l.ProductId), null, transfer.RequestedBy, ct);
        var people = new[] { transfer.RequestedBy, transfer.DispatchedBy, transfer.ReceivedBy }.OfType<Guid>().Distinct().ToArray();
        var names = await db.Users.AsNoTracking().Where(u => u.OrganizationId == actor.OrganizationId && people.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        var branches = await db.Branches.AsNoTracking().Where(b => b.OrganizationId == actor.OrganizationId
            && (b.Id == transfer.FromBranchId || b.Id == transfer.ToBranchId)).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var cost = SeesCost(actor);
        var moved = transfer.Status is TransferStatus.Dispatched or TransferStatus.Received;
        var received = transfer.Status == TransferStatus.Received;
        return new TransferDocument(transfer.Id, Display(DocumentKind.Transfer, transfer.Number), transfer.Status,
            transfer.FromBranchId, branches[transfer.FromBranchId], transfer.ToBranchId, branches[transfer.ToBranchId],
            transfer.Note, transfer.ReceiptNote, names[transfer.RequestedBy], transfer.RequestedAt,
            transfer.DispatchedBy is { } d ? names[d] : null, transfer.DispatchedAt,
            transfer.ReceivedBy is { } r ? names[r] : null, transfer.ReceivedAt,
            cost && moved ? transfer.Lines.Sum(l => l.Cost) : null,
            cost && received ? transfer.Lines.Sum(l => l.Cost - l.ReceivedValue) : null,
            transfer.Lines.OrderBy(l => l.LineNumber).Select(l => new TransferLineInfo(l.LineNumber, l.ProductId,
                products[l.ProductId].Code, products[l.ProductId].Name, products[l.ProductId].Unit, l.Requested, l.Dispatched,
                l.Received, cost && moved ? l.Cost : null, received ? l.Dispatched - l.Received : null)).ToList());
    }
}
