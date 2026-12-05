using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VegMarket.Application;
using VegMarket.Domain;
using VegMarket.Persistence;

namespace VegMarket.Api;

/// <summary>Business and owner details for the first-time setup.</summary>
public sealed record SetupRequest(string Organization, string Name, string TimeZone, string OwnerName, string Login, string Password);

internal static class Provisioning
{
    private const long SetupLock = 0x5645474D41525431; // Serializes first-time setup requests.

    public static async Task CreateOrganization(IServiceProvider services)
    {
        var config = services.GetRequiredService<IConfiguration>();
        string Read(string key) => config[$"Provisioning:{key}"]
            ?? throw new InvalidOperationException($"Configure Provisioning__{key}.");

        var request = new SetupRequest(Read("Slug"), Read("Name"), Read("TimeZone"), Read("OwnerName"), Read("Login"), Read("Password"));
        if (Problem(request) is { } problem)
            throw new InvalidOperationException(problem);
        await Create(services.GetRequiredService<MarketDb>(), services.GetRequiredService<IPasswordHasher<User>>(),
            services.GetRequiredService<TimeProvider>(), request, CancellationToken.None);
        Console.WriteLine($"Organization {request.Organization.ToLowerInvariant()} created.");
    }

    public static void MapSetup(this RouteGroupBuilder api) =>
        api.MapPost("/setup", Setup).WithTags("Setup").RequireRateLimiting("auth")
            .WithSummary("Create the first business and its owner. Works only once, with the Setup__Token app setting.");

    private static async Task<IResult> Setup(SetupRequest request, [FromHeader(Name = "X-Setup-Token")] string? token,
        IConfiguration config, MarketDb db, IPasswordHasher<User> hasher, TimeProvider clock, CancellationToken ct)
    {
        var expected = config["Setup:Token"];
        if (expected is not { Length: >= 32 })
            return Results.NotFound();
        if (token is null || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(expected)))
            return Results.Unauthorized();
        if (Problem(request) is { } problem)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["Setup"] = [problem] });

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({SetupLock})", ct);
        if (await db.Organizations.AnyAsync(ct))
            return Results.Problem(statusCode: 409, title: "Setup is already complete. Sign in with the owner account.");
        await Create(db, hasher, clock, request, ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(new { organization = request.Organization.ToLowerInvariant(), login = request.Login.ToLowerInvariant() });
    }

    private static string? Problem(SetupRequest request)
    {
        var login = new LoginValidator().Validate(new LoginRequest(request.Organization, request.Login, request.Password));
        if (!login.IsValid)
            return string.Join(" ", login.Errors.Select(x => x.ErrorMessage));
        var name = request.Name?.Trim() ?? "";
        var ownerName = request.OwnerName?.Trim() ?? "";
        if (name.Length is < 1 or > 100 || ownerName.Length is < 1 or > 100 ||
            request.TimeZone is not { Length: <= 64 } || !TimeZoneInfo.TryConvertIanaIdToWindowsId(request.TimeZone, out _) ||
            request.Password.Length < 12)
            return "Provide names, a valid IANA time zone such as Asia/Kolkata, and a password of at least 12 characters.";
        return null;
    }

    private static async Task Create(MarketDb db, IPasswordHasher<User> hasher, TimeProvider clock,
        SetupRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var organization = new Organization
        {
            Slug = request.Organization.ToLowerInvariant(), Name = request.Name.Trim(), TimeZone = request.TimeZone, CreatedAt = now
        };
        var owner = new User
        {
            OrganizationId = organization.Id, Login = request.Login.ToLowerInvariant(),
            Name = request.OwnerName.Trim(), Role = AccountRole.Owner, CreatedAt = now
        };
        owner.PasswordHash = hasher.HashPassword(owner, request.Password);
        db.AddRange(organization, owner);
        await db.SaveChangesAsync(ct);
    }
}
