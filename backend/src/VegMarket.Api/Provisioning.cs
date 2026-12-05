using FluentValidation;
using Microsoft.AspNetCore.Identity;
using VegMarket.Application;
using VegMarket.Domain;
using VegMarket.Persistence;

namespace VegMarket.Api;

internal static class Provisioning
{
    public static async Task CreateOrganization(IServiceProvider services)
    {
        var config = services.GetRequiredService<IConfiguration>();
        string Read(string key) => config[$"Provisioning:{key}"]
            ?? throw new InvalidOperationException($"Configure Provisioning__{key}.");

        var slug = Read("Slug");
        var name = Read("Name").Trim();
        var ownerName = Read("OwnerName").Trim();
        var timezone = Read("TimeZone");
        var password = Read("Password");
        var login = new LoginRequest(slug, Read("Login"), password);
        await services.GetRequiredService<LoginValidator>().ValidateAndThrowAsync(login);
        if (name.Length is < 1 or > 100 || ownerName.Length is < 1 or > 100 ||
            timezone.Length > 64 || !TimeZoneInfo.TryConvertIanaIdToWindowsId(timezone, out _) ||
            password.Length < 12)
            throw new InvalidOperationException("Provide names, a valid time zone, and a password of at least 12 characters.");

        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var organization = new Organization
        {
            Slug = slug.ToLowerInvariant(), Name = name, TimeZone = timezone, CreatedAt = now
        };
        var owner = new User
        {
            OrganizationId = organization.Id, Login = login.Login.ToLowerInvariant(),
            Name = ownerName, Role = AccountRole.Owner, CreatedAt = now
        };
        owner.PasswordHash = services.GetRequiredService<IPasswordHasher<User>>().HashPassword(owner, password);
        var db = services.GetRequiredService<MarketDb>();
        db.AddRange(organization, owner);
        await db.SaveChangesAsync();
        Console.WriteLine($"Organization {organization.Slug} created.");
    }
}
