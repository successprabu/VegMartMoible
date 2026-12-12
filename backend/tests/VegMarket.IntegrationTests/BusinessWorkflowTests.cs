using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using VegMarket.Application;
using VegMarket.Domain;
using VegMarket.Persistence;
using Xunit;

namespace VegMarket.IntegrationTests;

public sealed class BusinessWorkflowTests : IClassFixture<MarketFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter<AccountRole>(), new JsonStringEnumConverter<SellingUnit>() }
    };
    private const string Password = "test-only-passphrase";
    private readonly MarketFactory factory;

    public BusinessWorkflowTests(MarketFactory factory) => this.factory = factory;

    [Fact]
    public async Task TenantAndBranchGrantsGateAdministrativeActions()
    {
        using var northOwner = factory.Client();
        using var southOwner = factory.Client();
        await Login(northOwner, "north");
        await Login(southOwner, "south");
        var north = await Post<BranchInfo>(northOwner, "/branches", new CreateBranch("MAIN", "North", null));
        var south = await Post<BranchInfo>(southOwner, "/branches", new CreateBranch("MAIN", "South", null));
        var branches = await northOwner.GetFromJsonAsync<BranchInfo[]>("/api/v1/branches", JsonOptions);
        Assert.Equal(north.Id, Assert.Single(branches!).Id);
        using var foreignEdit = await northOwner.PutAsJsonAsync($"/api/v1/branches/{south.Id}", new UpdateBranch("X", null));
        Assert.Equal(HttpStatusCode.NotFound, foreignEdit.StatusCode);
        using var duplicate = await northOwner.PostAsJsonAsync("/api/v1/branches", new CreateBranch("main", "Duplicate", null));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using var foreignAssignment = await northOwner.PostAsJsonAsync("/api/v1/users",
            new CreateUser("staff", "Staff", Password, AccountRole.Staff, [new(south.Id, true)]), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, foreignAssignment.StatusCode);

        var staff = await Post<UserInfo>(northOwner, "/users",
            new CreateUser("staff", "Staff", Password, AccountRole.Staff, [new(north.Id, false)]));
        using var staffClient = factory.Client();
        await Login(staffClient, "north", "staff");
        using var forbidden = await staffClient.GetAsync("/api/v1/users");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var forbiddenAudit = await staffClient.GetAsync("/api/v1/audit");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenAudit.StatusCode);
        using var deniedEdit = await staffClient.PutAsJsonAsync($"/api/v1/branches/{north.Id}", new UpdateBranch("X", null));
        Assert.Equal(HttpStatusCode.NotFound, deniedEdit.StatusCode);
        using var grant = await northOwner.PutAsJsonAsync($"/api/v1/users/{staff.Id}", new UpdateUser(true, [new(north.Id, true)]));
        Assert.Equal(HttpStatusCode.NoContent, grant.StatusCode);
        using var permittedEdit = await staffClient.PutAsJsonAsync($"/api/v1/branches/{north.Id}", new UpdateBranch("Central", null));
        Assert.Equal(HttpStatusCode.NoContent, permittedEdit.StatusCode);
        using var deactivate = await northOwner.PutAsJsonAsync($"/api/v1/users/{staff.Id}", new UpdateUser(false, []));
        Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);
        using var afterDeactivation = await staffClient.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, afterDeactivation.StatusCode);
        var audit = (await northOwner.GetFromJsonAsync<AuditPage>("/api/v1/audit"))!;
        Assert.Contains(audit.Entries, x => x.Action == "branch.updated" && x.ActorName == "Staff" && x.EntityName == "Central");
        Assert.DoesNotContain(audit.Entries, x => x.EntityName == "South");
        var older = (await northOwner.GetFromJsonAsync<AuditPage>($"/api/v1/audit?before={audit.Entries[0].Id}"))!;
        Assert.Equal(audit.Entries.Skip(1), older.Entries);
    }

    [Fact]
    public async Task CatalogEnforcesTenantCategoryAndBranchAccess()
    {
        using var northOwner = factory.Client();
        using var southOwner = factory.Client();
        using var staffClient = factory.Client();
        await Login(northOwner, "north");
        await Login(southOwner, "south");
        var north = await Post<CategoryInfo>(northOwner, "/categories", new SaveCategory("காய்கறிகள்"));
        var south = await Post<CategoryInfo>(southOwner, "/categories", new SaveCategory("Fruit"));

        using var foreignCategory = await northOwner.PostAsJsonAsync("/api/v1/products",
            new CreateProduct(south.Id, "TOMATO", "Tomato", SellingUnit.Kilogram), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, foreignCategory.StatusCode);

        var product = await Post<ProductInfo>(northOwner, "/products",
            new CreateProduct(north.Id, "tomato-1", "Tomato", SellingUnit.Kilogram));
        var search = (await northOwner.GetFromJsonAsync<ProductPage>("/api/v1/products?search=tom",
            JsonOptions))!;
        Assert.Equal(product.Id, Assert.Single(search.Items).Id);
        var escaped = (await northOwner.GetFromJsonAsync<ProductPage>("/api/v1/products?search=%25", JsonOptions))!;
        Assert.Empty(escaped.Items);
        var after = (await northOwner.GetFromJsonAsync<ProductPage>("/api/v1/products?after=TOMATO-1", JsonOptions))!;
        Assert.Empty(after.Items);
        var foreignList = (await southOwner.GetFromJsonAsync<ProductPage>("/api/v1/products", JsonOptions))!;
        Assert.Empty(foreignList.Items);

        var branch = await Post<BranchInfo>(northOwner, "/branches", new CreateBranch("CATALOG", "Catalog", null));
        var staff = await Post<UserInfo>(northOwner, "/users",
            new CreateUser("catalogstaff", "Staff", Password, AccountRole.Staff, []));
        await Login(staffClient, "north", "catalogstaff");
        using var noBranch = await staffClient.GetAsync("/api/v1/products");
        Assert.Equal(HttpStatusCode.Forbidden, noBranch.StatusCode);
        using var assign = await northOwner.PutAsJsonAsync($"/api/v1/users/{staff.Id}", new UpdateUser(true, [new(branch.Id, false)]));
        Assert.Equal(HttpStatusCode.NoContent, assign.StatusCode);
        var visible = (await staffClient.GetFromJsonAsync<ProductPage>("/api/v1/products", JsonOptions))!;
        Assert.Equal(product.Id, Assert.Single(visible.Items).Id);
        using var forbidden = await staffClient.PutAsJsonAsync($"/api/v1/products/{product.Id}",
            new SaveProduct(north.Id, "Tomato", false));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var inactive = await northOwner.PutAsJsonAsync($"/api/v1/products/{product.Id}",
            new SaveProduct(north.Id, "Tomato", false));
        Assert.Equal(HttpStatusCode.NoContent, inactive.StatusCode);
        var hidden = (await staffClient.GetFromJsonAsync<ProductPage>("/api/v1/products", JsonOptions))!;
        Assert.Empty(hidden.Items);
    }

    [Fact]
    public async Task RefreshRotatesOnceAndLogoutRevokesAccess()
    {
        using var client = factory.Client();
        var tokens = await Login(client, "south");
        var path = "/api/v1/auth/refresh";
        var attempt = new RefreshRequest(tokens.RefreshToken);
        var responses = await Task.WhenAll(client.PostAsJsonAsync(path, attempt), client.PostAsJsonAsync(path, attempt));
        try
        {
            var success = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
            Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Unauthorized);
            var fresh = (await success.Content.ReadFromJsonAsync<TokenPair>())!;
            Assert.NotEqual(tokens.RefreshToken, fresh.RefreshToken);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fresh.AccessToken);
            using var logout = await client.PostAsync("/api/v1/auth/logout", null);
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
            using var profile = await client.GetAsync("/api/v1/auth/me");
            Assert.Equal(HttpStatusCode.Unauthorized, profile.StatusCode);
            using var refresh = await client.PostAsJsonAsync(path, new RefreshRequest(fresh.RefreshToken));
            Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }
    }

    [Fact]
    public async Task ChangePasswordNeedsTheCurrentPasswordAndReplacesTheOldOne()
    {
        using var owner = factory.Client();
        using var staffClient = factory.Client();
        await Login(owner, "north");
        await Post<UserInfo>(owner, "/users", new CreateUser("pwstaff", "Staff", Password, AccountRole.Staff, []));
        await Login(staffClient, "north", "pwstaff");
        const string newPassword = "another-test-passphrase";

        using var wrong = await staffClient.PostAsJsonAsync("/api/v1/auth/password", new ChangePassword("not-the-password", newPassword));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        using var changed = await staffClient.PostAsJsonAsync("/api/v1/auth/password", new ChangePassword(Password, newPassword));
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        using var stillSignedIn = await staffClient.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, stillSignedIn.StatusCode);

        using var anonymous = factory.Client();
        using var oldLogin = await anonymous.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("north", "pwstaff", Password));
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        using var newLogin = await anonymous.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("north", "pwstaff", newPassword));
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
    }

    [Fact]
    public async Task SetupIsHiddenWithoutATokenAndRefusedOnceABusinessExists()
    {
        var request = new { organization = "first", name = "First", timeZone = "Asia/Kolkata", ownerName = "Owner", login = "owner", password = Password };
        using (var client = factory.Client())
        {
            using var hidden = await client.PostAsJsonAsync("/api/v1/setup", request);
            Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        }

        const string token = "test-only-setup-token-0123456789abcdef";
        using var configured = factory.WithWebHostBuilder(builder => builder.UseSetting("Setup:Token", token));
        using var setupClient = configured.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });
        using var noToken = await setupClient.PostAsJsonAsync("/api/v1/setup", request);
        Assert.Equal(HttpStatusCode.Unauthorized, noToken.StatusCode);
        setupClient.DefaultRequestHeaders.Add("X-Setup-Token", token);
        using var alreadyDone = await setupClient.PostAsJsonAsync("/api/v1/setup", request);
        Assert.Equal(HttpStatusCode.Conflict, alreadyDone.StatusCode);
    }

    private static async Task<TokenPair> Login(HttpClient client, string organization, string login = "owner")
    {
        var tokens = await Post<TokenPair>(client, "/auth/login", new LoginRequest(organization, login, Password));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        return tokens;
    }

    private static async Task<T> Post<T>(HttpClient client, string path, object body)
    {
        using var response = await client.PostAsJsonAsync("/api/v1" + path, body, JsonOptions);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions))!;
    }
}

public sealed class MarketFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>One sign-in per test class keeps the suite under the login rate limit.</summary>
    public string? OwnerToken { get; set; }

    private readonly string? originalConnection = Environment.GetEnvironmentVariable("ConnectionStrings__Market");
    private readonly string? originalSigningKey = Environment.GetEnvironmentVariable("Auth__SigningKey");

    public HttpClient Client() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
    });

    public async Task InitializeAsync()
    {
        var connection = Environment.GetEnvironmentVariable("VEGMARKET_TEST_DATABASE")
            ?? throw new InvalidOperationException("Set VEGMARKET_TEST_DATABASE to a dedicated disposable PostgreSQL database.");
        var schema = $"test_{Guid.NewGuid():N}";
        await using (var postgres = new NpgsqlConnection(connection))
        {
            await postgres.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE SCHEMA {schema}", postgres);
            await create.ExecuteNonQueryAsync();
        }
        Environment.SetEnvironmentVariable("ConnectionStrings__Market",
            new NpgsqlConnectionStringBuilder(connection) { SearchPath = schema }.ConnectionString);
        Environment.SetEnvironmentVariable("Auth__SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MarketDb>();
        await db.Database.MigrateAsync();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var now = DateTimeOffset.UtcNow;
        foreach (var slug in new[] { "north", "south" })
        {
            var organization = new Organization { Slug = slug, Name = slug, TimeZone = "Asia/Kolkata", CreatedAt = now };
            var user = new User
            {
                OrganizationId = organization.Id, Login = "owner", Name = "Owner", Role = AccountRole.Owner,
                CreatedAt = now
            };
            user.PasswordHash = hasher.HashPassword(user, "test-only-passphrase");
            db.AddRange(organization, user);
        }
        await db.SaveChangesAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        Environment.SetEnvironmentVariable("ConnectionStrings__Market", originalConnection);
        Environment.SetEnvironmentVariable("Auth__SigningKey", originalSigningKey);
    }
}
