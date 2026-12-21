using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Piccolo.Api.Data;
using Piccolo.Api.Import;
using Piccolo.Api.Services;

if (args.Length >= 1 && args[0] == "import-catalog")
{
    return await CatalogImporter.RunAsync(args[1..]);
}

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// Configure Entity Framework Core with PostgreSQL (cloud) or SQLite (local default)
var connectionString = DatabaseConnectionHelper.ResolveConnectionString(builder.Configuration);
var usePostgres = DatabaseConnectionHelper.IsPostgres(connectionString);

if (usePostgres)
{
    var normalizedPostgres = DatabaseConnectionHelper.NormalizePostgresConnectionString(connectionString);
    builder.Services.AddDbContext<PostgresAppDbContext>(options =>
        options.UseNpgsql(normalizedPostgres));
    builder.Services.AddScoped<AppDbContext>(sp => sp.GetRequiredService<PostgresAppDbContext>());
}
else
{
    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseSqlite(connectionString));
}

// Register application services
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<PartnerService>();

// Register typed HttpClient for OpenFoodFactsService
builder.Services.AddHttpClient<OpenFoodFactsService>();

// Configure Clerk JWT authentication
var clerkAuthority = new[]
{
    builder.Configuration["Clerk:Authority"],
    Environment.GetEnvironmentVariable("CLERK_AUTHORITY"),
}.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        if (!string.IsNullOrWhiteSpace(clerkAuthority))
        {
            options.Authority = clerkAuthority;
        }
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = !string.IsNullOrWhiteSpace(clerkAuthority),
            ValidIssuer = clerkAuthority,
            ValidateAudience = false, // Clerk does not set an audience claim by default
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            // Clerk automatically exposes public signing keys via JWKS
        };
    });

builder.Services.AddAuthorization();

// Rate limiting (protects 6-digit partner pairing code endpoint against brute-force attempts)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("partner-accept-code", httpContext =>
    {
        var partitionKey =
            httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
            httpContext.Connection.RemoteIpAddress?.ToString() ??
            "anonymous";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
            });
    });
});

// Configure forwarded headers for cloud reverse proxies (Fly.io, Railway, Render)
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// Configure JSON serialization
builder.Services.ConfigureHttpJsonOptions(options =>
{
    // Serialize enums as kebab-case (e.g. SecondBreakfast -> "second-breakfast")
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower));
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
});

var allowedOriginsFromEnv = Environment.GetEnvironmentVariable("CORS_ALLOWED_ORIGINS")?
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

var allowedOrigins = allowedOriginsFromEnv is { Length: > 0 }
    ? allowedOriginsFromEnv
    : builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();

if (allowedOrigins == null || allowedOrigins.Length == 0)
{
    allowedOrigins = new[] { "http://localhost:3000", "http://localhost:3001" };
}

// Configure CORS
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyMethod()
            .AllowAnyHeader()
            .AllowCredentials(); // Allow credentials (Clerk sessions)
    });
});

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// Register MVC controllers with cycle handling and kebab-case enum serialization
builder.Services.AddControllers().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower));
    options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
});

var app = builder.Build();

// Optionally apply pending migrations on startup (enabled in cloud deployments)
var runMigrationsOnStartup = string.Equals(
    builder.Configuration["RUN_MIGRATIONS_ON_STARTUP"] ?? Environment.GetEnvironmentVariable("RUN_MIGRATIONS_ON_STARTUP"),
    "true",
    StringComparison.OrdinalIgnoreCase);

if (runMigrationsOnStartup)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}

// Respect reverse-proxy headers (must run before auth/CORS/rate-limiting)
app.UseForwardedHeaders();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Enable CORS
app.UseCors();

// Skip HTTPS redirection behind cloud TLS-terminating proxies or inside containers
var disableHttpsRedirection =
    string.Equals(Environment.GetEnvironmentVariable("DISABLE_HTTPS_REDIRECTION"), "true", StringComparison.OrdinalIgnoreCase) ||
    string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase);

if (!disableHttpsRedirection)
{
    app.UseHttpsRedirection();
}

// Authentication and authorization must run before rate limiting and MapControllers
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// Anonymous health-check endpoint for cloud platforms (Fly.io, Railway, etc.)
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

// Map API controllers
app.MapControllers();

app.Run();

return 0;

// Make the implicit Program class public so test projects can access it
public partial class Program { }
