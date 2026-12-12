using System.IdentityModel.Tokens.Jwt;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Npgsql;
using VegMarket.Api;
using VegMarket.Application;
using VegMarket.Domain;
using VegMarket.Infrastructure;
using VegMarket.Persistence;

var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("Market")
    ?? throw new InvalidOperationException("Configure ConnectionStrings__Market.");
var signingKey = builder.Configuration["Auth:SigningKey"]
    ?? throw new InvalidOperationException("Configure Auth__SigningKey.");
if (Convert.FromBase64String(signingKey).Length < 32)
    throw new InvalidOperationException("Auth__SigningKey must contain at least 32 random bytes encoded as Base64.");

var tokens = new Tokens(signingKey, TimeProvider.System);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(tokens);
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.Configure<PasswordHasherOptions>(options => options.IterationCount = 210_000);
builder.Services.AddDbContextPool<MarketDb>(options => options.UseNpgsql(connection, postgres =>
{
    postgres.SetPostgresVersion(17, 0);
    postgres.MigrationsAssembly(typeof(Program).Assembly.FullName);
}));
builder.Services.AddScoped<LoginValidator>();
builder.Services.AddScoped<ChangePasswordValidator>();
builder.Services.AddScoped<CreateBranchValidator>();
builder.Services.AddScoped<UpdateBranchValidator>();
builder.Services.AddScoped<CreateUserValidator>();
builder.Services.AddScoped<UpdateUserValidator>();
builder.Services.AddScoped<SaveCategoryValidator>();
builder.Services.AddScoped<CreateProductValidator>();
builder.Services.AddScoped<SaveProductValidator>();
builder.Services.AddScoped<CreatePartyValidator>();
builder.Services.AddScoped<SavePartyValidator>();
builder.Services.AddScoped<PostPurchaseValidator>();
builder.Services.AddScoped<PostSaleValidator>();
builder.Services.AddScoped<PostReturnValidator>();
builder.Services.AddScoped<PostAdjustmentValidator>();
builder.Services.AddScoped<SaveBranchProductValidator>();
builder.Services.AddScoped<PostSettlementValidator>();
builder.Services.AddScoped<PostExpenseValidator>();
builder.Services.AddScoped<PostWastageValidator>();
builder.Services.AddScoped<PostClosingValidator>();
builder.Services.AddScoped<PostTransferValidator>();
builder.Services.AddScoped<TransferStepValidator>();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<AccountRole>(allowIntegerValues: false));
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<SellingUnit>(allowIntegerValues: false));
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<PartyKind>(allowIntegerValues: false));
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<PaymentMode>(allowIntegerValues: false));
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<MovementKind>(allowIntegerValues: false));
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<DocumentKind>(allowIntegerValues: false));
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<AdjustmentReason>(allowIntegerValues: false));
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DatabaseConflictHandler>();
builder.Services.AddHealthChecks();
builder.Services.AddResponseCompression();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the accessToken returned by POST /api/v1/auth/login."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new()
    {
        ValidIssuer = Tokens.Issuer,
        ValidAudience = Tokens.Audience,
        IssuerSigningKey = tokens.Key,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ClockSkew = TimeSpan.FromSeconds(15)
    };
    options.Events = new()
    {
        OnTokenValidated = async context =>
        {
            var principal = context.Principal!;
            if (!Guid.TryParse(principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var userId)
                || !Guid.TryParse(principal.FindFirst(Tokens.SessionClaim)?.Value, out var sessionId))
            {
                context.Fail("Invalid session.");
                return;
            }

            var http = context.HttpContext;
            var db = http.RequestServices.GetRequiredService<MarketDb>();
            var now = http.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            var actor = await (
                from session in db.RefreshTokens.AsNoTracking()
                join user in db.Users.AsNoTracking()
                    on new { session.OrganizationId, Id = session.UserId } equals new { user.OrganizationId, user.Id }
                where session.Id == sessionId && session.UserId == userId && session.RevokedAt == null
                    && session.ExpiresAt > now && user.Active
                select new Actor(user.Id, user.OrganizationId, session.Id, user.Role))
                .SingleOrDefaultAsync(http.RequestAborted);
            if (actor is null)
                context.Fail("Session expired or revoked.");
            else
                http.Items[typeof(Actor)] = actor;
        }
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
// Set Database__MigrateOnStartup=true to apply pending EF migrations when the API starts.
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<MarketDb>().Database.MigrateAsync();
}
if (args.Contains("--provision-organization", StringComparer.Ordinal))
{
    await using var scope = app.Services.CreateAsyncScope();
    await Provisioning.CreateOrganization(scope.ServiceProvider);
    return;
}

// Azure App Service terminates TLS. Enable its HTTPS Only setting and configure
// trusted forwarded headers at the hosting boundary before using HTTPS redirection.
if (app.Configuration.GetValue<bool>("Hosting:UseForwardedHeaders"))
    app.UseForwardedHeaders(new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedProto });
app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment())
    app.UseHsts();
app.UseHttpsRedirection();
app.UseResponseCompression();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
// Swagger is on in Development. Elsewhere set Swagger__Enabled=true to turn it on, and remove the setting before launch.
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.MapHealthChecks("/health/live");
app.MapGet("/health/ready", async (MarketDb db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok() : Results.StatusCode(503));
var api = app.MapGroup("/api/v1");
api.MapAuth();
api.MapBusiness();
api.MapCatalog();
api.MapTrade();
api.MapSetup();
app.Run();

public partial class Program;

public sealed class DatabaseConflictHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var postgres = exception as PostgresException ?? exception.InnerException as PostgresException;
        if (postgres?.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure)
        {
            // Nothing was posted. The app retries with the same request id, so the retry cannot double-post.
            await Results.Problem(statusCode: 503, title: "The branch is busy. Try again.").ExecuteAsync(context);
            return true;
        }
        if (postgres?.SqlState != PostgresErrorCodes.UniqueViolation)
            return false;
        await Results.Problem(statusCode: 409, title: "A record with this identifier already exists.")
            .ExecuteAsync(context);
        return true;
    }
}
