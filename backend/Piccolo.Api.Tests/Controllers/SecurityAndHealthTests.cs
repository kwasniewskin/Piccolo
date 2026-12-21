using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Piccolo.Api.Data;
using Piccolo.Api.Import;
using Piccolo.Api.Models;
using Piccolo.Api.Tests.Helpers;

namespace Piccolo.Api.Tests.Controllers;

/// <summary>
/// Security, validation, rate-limiting, health-check, and PostgreSQL connection helper tests.
/// Uses its own WebApplicationFactory instance so rate-limit tests do not interfere with PartnerControllerTests.
/// </summary>
public class SecurityAndHealthTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;
    private readonly JsonSerializerOptions _jsonOptions;

    public SecurityAndHealthTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _jsonOptions = JsonHelper.GetApiJsonOptions();
        TestAuthHandler.SwitchToUser1();
    }

    [Fact]
    public async Task HealthEndpoint_ReturnsOk()
    {
        var response = await _client.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        doc.RootElement.GetProperty("status").GetString().Should().Be("ok");
    }

    [Fact]
    public async Task UpdateAndDeleteProduct_WhenOwnedByAnotherUser_ReturnsForbidden()
    {
        TestAuthHandler.SwitchToUser1();
        var product = ProductTestHelper.CreateValidProduct($"User1 Private {Guid.NewGuid():N}");
        var createResponse = await _client.PostAsJsonAsync("/api/products", product);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createResponse.Content.ReadFromJsonAsync<Product>(_jsonOptions);
        created.Should().NotBeNull();
        created!.CreatedByUserId.Should().Be(TestAuthHandler.TestUser1ClerkId);
        created.IsVerified.Should().BeFalse();

        try
        {
            TestAuthHandler.SwitchToUser2();
            var updatePayload = ProductTestHelper.CreateValidProduct("Hijacked Name");
            var updateResponse = await _client.PutAsJsonAsync($"/api/products/{created.Id}", updatePayload);
            updateResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

            var deleteResponse = await _client.DeleteAsync($"/api/products/{created.Id}");
            deleteResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        finally
        {
            TestAuthHandler.SwitchToUser1();
        }
    }

    [Fact]
    public async Task UpdateAndDeleteProduct_WhenVerifiedCatalogProduct_ReturnsForbidden()
    {
        int verifiedProductId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var catalogProduct = new Product
            {
                Name = $"Catalog Verified {Guid.NewGuid():N}",
                CaloriesPer100g = 120,
                ProteinPer100g = 10,
                FatPer100g = 2,
                CarbsPer100g = 15,
                IsVerified = true,
                DataSource = "USDA_FND",
                Kind = "generic"
            };
            db.Products.Add(catalogProduct);
            await db.SaveChangesAsync();
            verifiedProductId = catalogProduct.Id;
        }

        var updatePayload = ProductTestHelper.CreateValidProduct("Tampered Catalog Product");
        var updateResponse = await _client.PutAsJsonAsync($"/api/products/{verifiedProductId}", updatePayload);
        updateResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var deleteResponse = await _client.DeleteAsync($"/api/products/{verifiedProductId}");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DeleteSampleProducts_OnlyDeletesCurrentUsersSampleProducts()
    {
        int user1SampleId;
        int user2SampleId;

        TestAuthHandler.SwitchToUser1();
        var user1Prod = ProductTestHelper.CreateValidProduct($"SampleU1_{Guid.NewGuid():N}");
        var r1 = await _client.PostAsJsonAsync("/api/products", user1Prod);
        user1SampleId = (await r1.Content.ReadFromJsonAsync<Product>(_jsonOptions))!.Id;

        try
        {
            TestAuthHandler.SwitchToUser2();
            var user2Prod = ProductTestHelper.CreateValidProduct($"SampleU2_{Guid.NewGuid():N}");
            var r2 = await _client.PostAsJsonAsync("/api/products", user2Prod);
            user2SampleId = (await r2.Content.ReadFromJsonAsync<Product>(_jsonOptions))!.Id;

            var deleteResponse = await _client.DeleteAsync("/api/products/sample-products");
            deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);

            // User 2's sample product was deleted, while User 1's remains intact
            (await _client.GetAsync($"/api/products/{user2SampleId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await _client.GetAsync($"/api/products/{user1SampleId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            TestAuthHandler.SwitchToUser1();
        }
    }

    [Fact]
    public async Task CreateProduct_WithNegativeNutrition_ReturnsBadRequest()
    {
        var negativeProduct = ProductTestHelper.CreateValidProduct($"Negative {Guid.NewGuid():N}");
        negativeProduct.CaloriesPer100g = -10;

        var response = await _client.PostAsJsonAsync("/api/products", negativeProduct);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var negativeOptional = ProductTestHelper.CreateValidProduct($"NegativeSalt {Guid.NewGuid():N}");
        negativeOptional.SaltPer100g = -0.5f;

        var optionalResponse = await _client.PostAsJsonAsync("/api/products", negativeOptional);
        optionalResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateDiaryEntry_WithInvalidAmountsOrNegativeCustomMacros_ReturnsBadRequest()
    {
        var product = ProductTestHelper.CreateValidProduct($"DiaryValProd {Guid.NewGuid():N}");
        var prodResponse = await _client.PostAsJsonAsync("/api/products", product);
        var createdProduct = await prodResponse.Content.ReadFromJsonAsync<Product>(_jsonOptions);

        // Product-linked diary entry with zero or negative grams must fail
        var zeroGramsDto = new CreateDiaryEntryDto
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow),
            MealType = MealType.Breakfast,
            ProductId = createdProduct!.Id,
            AmountInGrams = 0
        };
        (await _client.PostAsJsonAsync("/api/diary", zeroGramsDto, _jsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var negGramsDto = new CreateDiaryEntryDto
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow),
            MealType = MealType.Breakfast,
            ProductId = createdProduct.Id,
            AmountInGrams = -50
        };
        (await _client.PostAsJsonAsync("/api/diary", negGramsDto, _jsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Quick Add with negative calories must fail
        var negCustomDto = new CreateDiaryEntryDto
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow),
            MealType = MealType.Snack,
            AmountInGrams = 0,
            CustomName = "Invalid Quick Add",
            CustomCalories = -100,
            CustomProtein = 5,
            CustomFat = 2,
            CustomCarbs = 10
        };
        (await _client.PostAsJsonAsync("/api/diary", negCustomDto, _jsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Quick Add with AmountInGrams = 0 and non-negative macros remains allowed
        var validQuickAddDto = new CreateDiaryEntryDto
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow),
            MealType = MealType.Snack,
            AmountInGrams = 0,
            CustomName = "Valid Quick Add",
            CustomCalories = 150,
            CustomProtein = 10,
            CustomFat = 5,
            CustomCarbs = 15
        };
        (await _client.PostAsJsonAsync("/api/diary", validQuickAddDto, _jsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task UpdateGoals_WithNegativeValues_ReturnsBadRequest()
    {
        var invalidGoals = new GoalsDto
        {
            Kcal = -2000,
            Protein = 150,
            Fat = 60,
            Carbs = 200
        };

        var response = await _client.PutAsJsonAsync("/api/goals", invalidGoals, _jsonOptions);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AcceptPairingCode_ExceedingRateLimit_ReturnsTooManyRequests()
    {
        // Use a dedicated factory so the 5/min fixed-window bucket is completely fresh
        await using var rateLimitFactory = new CustomWebApplicationFactory();
        var client = rateLimitFactory.CreateClient();
        TestAuthHandler.SwitchToUser1();

        HttpStatusCode? sixthStatus = null;
        for (int i = 1; i <= 6; i++)
        {
            var resp = await client.PostAsJsonAsync(
                "/api/partner/accept-code",
                new AcceptPairingCodeRequest { Code = "000000" },
                _jsonOptions);

            if (i <= 5)
            {
                resp.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
            }
            else
            {
                sixthStatus = resp.StatusCode;
            }
        }

        sixthStatus.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public void DatabaseConnectionHelper_NormalizesNeonPostgresUri()
    {
        const string neonUri =
            "postgresql://piccolo_user:p%40ss%21word@ep-cool-forest-123456.eu-central-1.aws.neon.tech/neondb?sslmode=require&channel_binding=require";

        DatabaseConnectionHelper.IsPostgres(neonUri).Should().BeTrue();
        DatabaseConnectionHelper.IsPostgres("Data Source=piccolo.db").Should().BeFalse();

        var normalized = DatabaseConnectionHelper.NormalizePostgresConnectionString(neonUri);
        var builder = new NpgsqlConnectionStringBuilder(normalized);

        builder.Host.Should().Be("ep-cool-forest-123456.eu-central-1.aws.neon.tech");
        builder.Port.Should().Be(5432);
        builder.Database.Should().Be("neondb");
        builder.Username.Should().Be("piccolo_user");
        builder.Password.Should().Be("p@ss!word");
        builder.SslMode.Should().Be(SslMode.Require);
        builder.ChannelBinding.Should().Be(ChannelBinding.Require);
    }

    [Fact]
    public async Task UpdateDiaryEntry_WithInvalidAmountOrNegativeCustomMacros_ReturnsBadRequest()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var product = ProductTestHelper.CreateValidProduct($"UpdateValProd {Guid.NewGuid():N}");
        var prodResp = await _client.PostAsJsonAsync("/api/products", product);
        var createdProduct = await prodResp.Content.ReadFromJsonAsync<Product>(_jsonOptions);

        // Create valid product-linked entry
        var prodEntryResp = await _client.PostAsJsonAsync("/api/diary", new CreateDiaryEntryDto
        {
            Date = today,
            MealType = MealType.Lunch,
            ProductId = createdProduct!.Id,
            AmountInGrams = 100
        }, _jsonOptions);
        prodEntryResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var prodEntry = await prodEntryResp.Content.ReadFromJsonAsync<DiaryEntry>(_jsonOptions);

        // Update product-linked entry with zero and negative grams -> 400
        (await _client.PutAsJsonAsync($"/api/diary/{prodEntry!.Id}", new UpdateDiaryEntryDto
        {
            Date = today,
            MealType = MealType.Lunch,
            AmountInGrams = 0
        }, _jsonOptions)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await _client.PutAsJsonAsync($"/api/diary/{prodEntry.Id}", new UpdateDiaryEntryDto
        {
            Date = today,
            MealType = MealType.Lunch,
            AmountInGrams = -25
        }, _jsonOptions)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Create valid Quick Add entry
        var quickResp = await _client.PostAsJsonAsync("/api/diary", new CreateDiaryEntryDto
        {
            Date = today,
            MealType = MealType.Snack,
            AmountInGrams = 0,
            CustomName = "Valid Quick",
            CustomCalories = 120,
            CustomProtein = 10,
            CustomFat = 4,
            CustomCarbs = 12
        }, _jsonOptions);
        quickResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var quickEntry = await quickResp.Content.ReadFromJsonAsync<DiaryEntry>(_jsonOptions);

        // Update Quick Add with negative CustomCalories -> 400
        (await _client.PutAsJsonAsync($"/api/diary/{quickEntry!.Id}", new UpdateDiaryEntryDto
        {
            Date = today,
            MealType = MealType.Snack,
            CustomCalories = -50
        }, _jsonOptions)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public void DatabaseConnectionHelper_ResolveConnectionString_RespectsPrecedence()
    {
        var originalEnv = Environment.GetEnvironmentVariable("DATABASE_URL");
        try
        {
            Environment.SetEnvironmentVariable("DATABASE_URL", "postgresql://env-host/envdb");

            var defaultConfig = new ConfigurationBuilder().AddInMemoryCollection().Build();
            DatabaseConnectionHelper.ResolveConnectionString(defaultConfig)
                .Should().Be("postgresql://env-host/envdb");

            var withDbUrlKey = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DATABASE_URL"] = "postgresql://config-host/configdb"
                })
                .Build();
            DatabaseConnectionHelper.ResolveConnectionString(withDbUrlKey)
                .Should().Be("postgresql://config-host/configdb");

            var withConnectionString = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = "Data Source=override.db",
                    ["DATABASE_URL"] = "postgresql://config-host/configdb"
                })
                .Build();
            DatabaseConnectionHelper.ResolveConnectionString(withConnectionString)
                .Should().Be("Data Source=override.db");

            Environment.SetEnvironmentVariable("DATABASE_URL", null);
            DatabaseConnectionHelper.ResolveConnectionString(defaultConfig)
                .Should().Be(DatabaseConnectionHelper.DefaultSqliteConnection);
        }
        finally
        {
            Environment.SetEnvironmentVariable("DATABASE_URL", originalEnv);
        }
    }

    [Fact]
    public async Task CatalogImporter_WithConnectionFlag_DryRunSucceeds()
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), $"piccolo_conn_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            var dbPath = Path.Combine(tmpDir, "conn-test.db");
            var jsonl = Path.Combine(tmpDir, "products.v1.jsonl");
            await File.WriteAllLinesAsync(jsonl, new[]
            {
                "{\"source\":\"USDA_FND\",\"externalId\":\"c1\",\"name\":\"Jablko\",\"kind\":\"generic\",\"isVerified\":true,\"per100g\":{\"kcal\":52,\"protein\":0.3,\"fat\":0.2,\"carbs\":13.8},\"units\":[]}"
            });

            var exitCode = await CatalogImporter.RunAsync(new[]
            {
                jsonl,
                "--connection", $"Data Source={dbPath}",
                "--dry-run",
                "--no-backup"
            });

            exitCode.Should().Be(0);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(tmpDir))
                Directory.Delete(tmpDir, recursive: true);
        }
    }
}
