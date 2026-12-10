using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VegMarket.Application;
using VegMarket.Domain;
using VegMarket.Persistence;

namespace VegMarket.Api;

internal static class BusinessEndpoints
{
    public static void MapBusiness(this RouteGroupBuilder api)
    {
        var branches = api.MapGroup("/branches").RequireAuthorization().WithTags("Branches");
        branches.MapGet("", ListBranches);
        branches.MapPost("", AddBranch);
        branches.MapPut("/{id:guid}", EditBranch);

        var users = api.MapGroup("/users").RequireAuthorization().WithTags("Users");
        users.MapGet("", ListUsers);
        users.MapPost("", AddUser);
        users.MapPut("/{id:guid}", EditUser);
        api.MapGet("/audit", ListAudit).RequireAuthorization().WithTags("Audit");
    }

    private static async Task<List<BranchInfo>> ListBranches(HttpContext http, MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        return await ScopedBranches(db, actor)
            .OrderBy(b => b.Name).ThenBy(b => b.Id)
            .Select(b => new BranchInfo(b.Id, b.Code, b.Name, b.Address,
                actor.IsOwner || db.UserBranches.Any(g => g.OrganizationId == actor.OrganizationId &&
                    g.UserId == actor.Id && g.BranchId == b.Id && g.CanEditBranch)))
            .ToListAsync(ct);
    }

    private static async Task<IResult> AddBranch(CreateBranch input, CreateBranchValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!actor.IsOwner)
            return Results.Forbid();
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;

        var now = clock.GetUtcNow();
        var branch = new Branch
        {
            OrganizationId = actor.OrganizationId, Code = input.Code.ToUpperInvariant(),
            Name = input.Name.Trim(), Address = Optional(input.Address), CreatedAt = now, CreatedBy = actor.Id
        };
        db.Add(branch);
        Audit(db, actor, branch.Id, "branch.created", now);
        await db.SaveChangesAsync(ct);
        return Results.Json(new BranchInfo(branch.Id, branch.Code, branch.Name, branch.Address, true), statusCode: 201);
    }

    private static async Task<IResult> EditBranch(Guid id, UpdateBranch input, UpdateBranchValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;

        var now = clock.GetUtcNow();
        var name = input.Name.Trim();
        var address = Optional(input.Address);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var changed = await ScopedBranches(db, actor).Where(b => b.Id == id &&
                (actor.IsOwner || db.UserBranches.Any(g => g.OrganizationId == actor.OrganizationId &&
                    g.UserId == actor.Id && g.BranchId == b.Id && g.CanEditBranch)))
            .ExecuteUpdateAsync(set => set.SetProperty(b => b.Name, name).SetProperty(b => b.Address, address)
                .SetProperty(b => b.UpdatedAt, now).SetProperty(b => b.UpdatedBy, actor.Id), ct);
        if (changed == 0)
            return Results.NotFound();
        Audit(db, actor, id, "branch.updated", now);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ListUsers(int? offset, HttpContext http, MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!actor.IsOwner)
            return Results.Forbid();
        return Results.Ok(await db.Users.AsNoTracking().Where(x => x.OrganizationId == actor.OrganizationId)
            .OrderBy(x => x.Id).Skip(Math.Max(0, offset ?? 0)).Take(50)
            .Select(x => new UserInfo(x.Id, x.Login, x.Name, x.Role, x.Active,
                db.UserBranches.Where(g => g.OrganizationId == actor.OrganizationId && g.UserId == x.Id)
                    .Select(g => new Assignment(g.BranchId, g.CanEditBranch)).ToArray()))
            .ToListAsync(ct));
    }

    private static async Task<IResult> ListAudit(Guid? before, HttpContext http, MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!actor.IsOwner)
            return Results.Forbid();
        var query = db.AuditLogs.AsNoTracking().Where(x => x.OrganizationId == actor.OrganizationId);
        if (before is { } beforeId)
        {
            var anchor = await query.Where(x => x.Id == beforeId).Select(x => new { x.CreatedAt, x.Id })
                .SingleOrDefaultAsync(ct);
            if (anchor is null)
                return Results.NotFound();
            query = query.Where(x => x.CreatedAt < anchor.CreatedAt ||
                (x.CreatedAt == anchor.CreatedAt && x.Id.CompareTo(anchor.Id) < 0));
        }

        const int pageSize = 50;
        var page = query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(pageSize + 1);
        var events = await (
            from entry in page
            join author in db.Users.AsNoTracking() on new { entry.OrganizationId, Id = entry.ActorId }
                equals new { author.OrganizationId, author.Id }
            orderby entry.CreatedAt descending, entry.Id descending
            select new AuditInfo(entry.Id, entry.Action, author.Name,
                entry.Action.StartsWith("branch.")
                    ? db.Branches.Where(b => b.OrganizationId == entry.OrganizationId && b.Id == entry.EntityId)
                        .Select(b => b.Name).FirstOrDefault()
                    : entry.Action.StartsWith("product.")
                    ? db.Products.Where(p => p.OrganizationId == entry.OrganizationId && p.Id == entry.EntityId)
                        .Select(p => p.Name).FirstOrDefault()
                    : entry.Action.StartsWith("party.")
                    ? db.Parties.Where(p => p.OrganizationId == entry.OrganizationId && p.Id == entry.EntityId)
                        .Select(p => p.Name).FirstOrDefault()
                    : entry.Action.StartsWith("sale.") || entry.Action.StartsWith("purchase.") ? null
                    : entry.Action.StartsWith("category.")
                    ? db.ProductCategories.Where(c => c.OrganizationId == entry.OrganizationId && c.Id == entry.EntityId)
                        .Select(c => c.Name).FirstOrDefault()
                    : db.Users.Where(u => u.OrganizationId == entry.OrganizationId && u.Id == entry.EntityId)
                        .Select(u => u.Name).FirstOrDefault(),
                entry.CreatedAt)).ToListAsync(ct);
        var hasNextPage = events.Count > pageSize;
        if (hasNextPage)
            events.RemoveAt(pageSize);
        return Results.Ok(new AuditPage(events, hasNextPage ? events[^1].Id : null));
    }

    private static async Task<IResult> AddUser(CreateUser input, CreateUserValidator validator, HttpContext http,
        MarketDb db, IPasswordHasher<User> hasher, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!actor.IsOwner)
            return Results.Forbid();
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        if (!await ValidBranches(db, actor, input.Branches, ct))
            return InvalidBranches();

        var now = clock.GetUtcNow();
        var user = new User
        {
            OrganizationId = actor.OrganizationId, Login = input.Login.ToLowerInvariant(),
            Name = input.Name.Trim(), Role = input.Role, CreatedAt = now, CreatedBy = actor.Id
        };
        user.PasswordHash = hasher.HashPassword(user, input.Password);
        db.Add(user);
        AddAssignments(db, user.OrganizationId, user.Id, input.Branches);
        Audit(db, actor, user.Id, "user.created", now);
        await db.SaveChangesAsync(ct);
        return Results.Json(new UserInfo(user.Id, user.Login, user.Name, user.Role, user.Active, input.Branches),
            statusCode: 201);
    }

    private static async Task<IResult> EditUser(Guid id, UpdateUser input, UpdateUserValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!actor.IsOwner)
            return Results.Forbid();
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        if (!await ValidBranches(db, actor, input.Branches, ct))
            return InvalidBranches();

        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var changed = await db.Users.Where(x => x.OrganizationId == actor.OrganizationId && x.Id == id &&
                x.Role != AccountRole.Owner)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Active, input.Active)
                .SetProperty(x => x.UpdatedAt, now).SetProperty(x => x.UpdatedBy, actor.Id), ct);
        if (changed == 0)
            return Results.NotFound();
        await db.UserBranches.Where(x => x.OrganizationId == actor.OrganizationId && x.UserId == id)
            .ExecuteDeleteAsync(ct);
        AddAssignments(db, actor.OrganizationId, id, input.Branches);
        if (!input.Active)
            await db.RefreshTokens.Where(x => x.OrganizationId == actor.OrganizationId && x.UserId == id &&
                    x.RevokedAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.RevokedAt, now), ct);
        Audit(db, actor, id, "user.updated", now);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }

    private static IQueryable<Branch> ScopedBranches(MarketDb db, Actor actor) =>
        db.Branches.AsNoTracking().Where(x => x.OrganizationId == actor.OrganizationId &&
            (actor.IsOwner || db.UserBranches.Any(g => g.OrganizationId == actor.OrganizationId &&
                g.UserId == actor.Id && g.BranchId == x.Id)));

    private static async Task<bool> ValidBranches(MarketDb db, Actor actor, Assignment[] assignments, CancellationToken ct)
    {
        if (assignments.Length == 0)
            return true;
        var ids = assignments.Select(x => x.BranchId).ToArray();
        return await db.Branches.CountAsync(x => x.OrganizationId == actor.OrganizationId && ids.Contains(x.Id), ct)
            == ids.Length;
    }

    private static IResult InvalidBranches() => Results.ValidationProblem(
        new Dictionary<string, string[]> { ["branches"] = ["One or more branch assignments are invalid."] });

    private static string? Optional(string? input) => string.IsNullOrWhiteSpace(input) ? null : input.Trim();

    private static void AddAssignments(MarketDb db, Guid organizationId, Guid id, Assignment[] assignments) =>
        db.UserBranches.AddRange(assignments.Select(x => new BranchMembership
        {
            OrganizationId = organizationId, UserId = id, BranchId = x.BranchId, CanEditBranch = x.CanEditBranch
        }));

    internal static void Audit(MarketDb db, Actor actor, Guid id, string action, DateTimeOffset now) =>
        db.AuditLogs.Add(new AuditEntry
        {
            OrganizationId = actor.OrganizationId, ActorId = actor.Id, EntityId = id, Action = action, CreatedAt = now
        });
}
