using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VegMarket.Application;
using VegMarket.Domain;
using VegMarket.Infrastructure;
using VegMarket.Persistence;

namespace VegMarket.Api;

internal static class AuthEndpoints
{
    public static void MapAuth(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Authentication").AddEndpointFilter(async (invocation, next) =>
        {
            invocation.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(invocation);
        });
        auth.MapPost("/login", Login).RequireRateLimiting("auth");
        auth.MapPost("/refresh", Refresh).RequireRateLimiting("auth");
        auth.MapPost("/logout", Logout).RequireAuthorization();
        auth.MapGet("/me", Me).RequireAuthorization();
        auth.MapPost("/password", ChangePassword).RequireAuthorization().RequireRateLimiting("auth");
    }

    private static async Task<IResult> Login(LoginRequest request, LoginValidator validator, MarketDb db,
        IPasswordHasher<User> hasher, Tokens tokens, TimeProvider clock, CancellationToken ct)
    {
        if (await Input.Errors(validator, request, ct) is { } errors)
            return errors;
        var org = request.Organization.ToLowerInvariant();
        var login = request.Login.ToLowerInvariant();
        var user = await (
            from account in db.Users
            join organization in db.Organizations on account.OrganizationId equals organization.Id
            where organization.Slug == org && account.Login == login
            select account).SingleOrDefaultAsync(ct);
        if (user is null || !user.Active ||
            hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
            return Results.Unauthorized();

        // Serialize session creation with account deactivation. The credentials
        // were checked first so the password hash does not hold a database lock.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var active = await db.Database.SqlQuery<bool>(
            $"""SELECT "Active" AS "Value" FROM "Users" WHERE "OrganizationId" = {user.OrganizationId} AND "Id" = {user.Id} FOR UPDATE""")
            .ToListAsync(ct);
        if (active is not [true])
            return Results.Unauthorized();

        var refreshToken = Tokens.NewRefreshToken();
        var session = new Session
        {
            OrganizationId = user.OrganizationId, UserId = user.Id,
            RefreshHash = Tokens.Hash(refreshToken), ExpiresAt = clock.GetUtcNow().AddDays(14)
        };
        db.RefreshTokens.Add(session);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(tokens.Issue(session, refreshToken));
    }

    private static async Task<IResult> Refresh(RefreshRequest request, MarketDb db, Tokens tokens,
        TimeProvider clock, CancellationToken ct)
    {
        if (request.RefreshToken is not { Length: 43 })
            return Results.Unauthorized();
        var hash = Tokens.Hash(request.RefreshToken);
        var now = clock.GetUtcNow();
        var valid = db.RefreshTokens.Where(session => session.RefreshHash == hash &&
            session.RevokedAt == null && session.ExpiresAt > now &&
            db.Users.Any(user => user.OrganizationId == session.OrganizationId &&
                user.Id == session.UserId && user.Active));
        var session = await valid.AsNoTracking().SingleOrDefaultAsync(ct);
        if (session is null)
            return Results.Unauthorized();

        var refreshToken = Tokens.NewRefreshToken();
        var newHash = Tokens.Hash(refreshToken);
        var updated = await valid.ExecuteUpdateAsync(set => set.SetProperty(s => s.RefreshHash, newHash), ct);
        return updated == 1 ? Results.Ok(tokens.Issue(session, refreshToken)) : Results.Unauthorized();
    }

    private static async Task<IResult> Logout(HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        await db.RefreshTokens.Where(x => x.OrganizationId == actor.OrganizationId && x.Id == actor.SessionId)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.RevokedAt, clock.GetUtcNow()), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ChangePassword(ChangePassword request, ChangePasswordValidator validator,
        HttpContext http, MarketDb db, IPasswordHasher<User> hasher, TimeProvider clock, CancellationToken ct)
    {
        if (await Input.Errors(validator, request, ct) is { } errors)
            return errors;
        var actor = Actor.From(http);
        var user = await db.Users.SingleAsync(x => x.OrganizationId == actor.OrganizationId && x.Id == actor.Id, ct);
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(request.CurrentPassword)] = ["The current password is incorrect."]
            });

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        user.PasswordHash = hasher.HashPassword(user, request.NewPassword);
        await db.SaveChangesAsync(ct);
        // Sign out every other device that used the old password.
        await db.RefreshTokens.Where(x => x.OrganizationId == actor.OrganizationId && x.UserId == actor.Id &&
                x.Id != actor.SessionId && x.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.RevokedAt, clock.GetUtcNow()), ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<Profile> Me(HttpContext http, MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        return await (
            from user in db.Users.AsNoTracking()
            join organization in db.Organizations.AsNoTracking() on user.OrganizationId equals organization.Id
            where user.Id == actor.Id && user.OrganizationId == actor.OrganizationId
            select new Profile(user.Id, organization.Id, organization.Name, organization.TimeZone, user.Name, user.Role))
            .SingleAsync(ct);
    }
}
