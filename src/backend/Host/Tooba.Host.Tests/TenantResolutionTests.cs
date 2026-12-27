using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Tooba.BuildingBlocks;
using Tooba.Host.Configuration;
using Xunit;

namespace Tooba.Host.Tests;

/// <summary>
/// نرمال‌سازی Host فقط برای routing است و TenantId تولید نمی‌کند.
/// </summary>
public sealed class HostNormalizerTests
{
    [Theory]
    [InlineData("ALPHA.LOCALHOST", "alpha.localhost")]
    [InlineData("alpha.localhost:443", "alpha.localhost")]
    [InlineData("alpha.localhost:5088", "alpha.localhost")]
    [InlineData("alpha.localhost.", "alpha.localhost")]
    public void Normalizes_host_case_port_and_trailing_dot(string input, string expected)
    {
        Assert.True(HostNormalizer.TryNormalize(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Fact]
    public void Rejects_empty_host()
    {
        Assert.False(HostNormalizer.TryNormalize(" ", out _));
    }
}

/// <summary>
/// پیکربندی نامعتبر (Host/Tenant تکراری) باید در شروع رد شود.
/// </summary>
public sealed class PlatformOptionsValidatorTests
{
    [Theory]
    [InlineData("tenant-alpha", "Host=db;Database=b", false)]
    [InlineData("tenant-bravo", "Database=a;Host=DB.;Port=5432;Username=other", false)]
    [InlineData("tenant-bravo", "Host=db;Database=b", true)]
    [InlineData("tenant-bravo", "Host=db;Port=5433;Database=a", true)]
    public void Store_database_ownership_is_unique(string reference, string second, bool allowed)
    {
        var options = OutboxTestPlatform.TwoTenants("Host=db;Database=a", second);
        options.SingleStore.Tenants[1].ConnectionReference = reference;
        var result = new PlatformOptionsValidator().Validate(null, options);
        Assert.Equal(allowed, result.Succeeded);
    }

    [Fact]
    public void Duplicate_host_mapping_is_rejected()
    {
        var options = SampleSingleStore();
        options.SingleStore.Tenants.Add(new TenantRecordOptions
        {
            TenantId = "store-beta",
            ConnectionReference = "Tenant:beta",
            Hosts = ["alpha.localhost"],
        });

        var result = new PlatformOptionsValidator().Validate(null, options);
        Assert.False(result.Succeeded);
        Assert.Contains("Duplicate host", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Duplicate_tenant_id_is_rejected()
    {
        var options = SampleSingleStore();
        options.SingleStore.Tenants.Add(new TenantRecordOptions
        {
            TenantId = "store-alpha",
            ConnectionReference = "Tenant:other",
            Hosts = ["other.localhost"],
        });

        var result = new PlatformOptionsValidator().Validate(null, options);
        Assert.False(result.Succeeded);
        Assert.Contains("Duplicate TenantId", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Invalid_edition_is_rejected()
    {
        var options = new ToobaPlatformOptions { Edition = "Hybrid" };
        var result = new PlatformOptionsValidator().Validate(null, options);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public void Production_unset_edition_is_rejected()
    {
        var options = new ToobaPlatformOptions { Edition = "Unset" };
        var environment = new FakeHostEnvironment("Production");
        var result = new PlatformOptionsValidator(environment).Validate(null, options);
        Assert.False(result.Succeeded);
        Assert.Contains("Production requires Tooba:Edition", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Production_marketplace_rejects_missing_store_commerce()
    {
        var options = SampleMarketplace();
        options.StoreCommerce = new StoreCommerceOptions();

        var result = Production(environment => new PlatformOptionsValidator(environment)).Validate(null, options);

        Assert.False(result.Succeeded);
        Assert.Contains("Market", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Production_marketplace_rejects_invalid_sales_channel()
    {
        var options = SampleMarketplace();
        options.StoreCommerce.SalesChannel = "Marketplce";

        var result = Production(environment => new PlatformOptionsValidator(environment)).Validate(null, options);

        Assert.False(result.Succeeded);
        Assert.Contains("SalesChannel", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Production_marketplace_accepts_complete_valid_store_commerce()
    {
        var options = SampleMarketplace();

        var result = Production(environment => new PlatformOptionsValidator(environment)).Validate(null, options);

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    [Fact]
    public void Marketplace_merchandising_binding_is_explicit_and_empty_is_invalid()
    {
        var options = SampleMarketplace();
        Assert.Null(PlatformOptionsValidator.BuildRegistry(options).DeploymentStoreCommerce.MerchandisingStoreId);
        var id = Guid.NewGuid();
        options.StoreCommerce.MerchandisingStoreId = id;
        Assert.Equal(id, PlatformOptionsValidator.BuildRegistry(options).DeploymentStoreCommerce.MerchandisingStoreId);
        options.StoreCommerce.MerchandisingStoreId = Guid.Empty;
        Assert.False(new PlatformOptionsValidator().Validate(null, options).Succeeded);
    }

    [Fact]
    public void SingleStore_merchandising_bindings_are_per_tenant_and_aliases_share_the_same_record()
    {
        var options = SampleSingleStore();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        options.StoreCommerce = new StoreCommerceOptions { MerchandisingStoreId = Guid.NewGuid() };
        options.SingleStore.Tenants[0].StoreCommerce = new StoreCommerceOptions { MerchandisingStoreId = first };
        options.SingleStore.Tenants[0].Hosts.Add("alias.localhost");
        options.SingleStore.Tenants.Add(new TenantRecordOptions
        {
            TenantId = "store-beta",
            ConnectionReference = "Tenant:beta",
            Hosts = ["beta.localhost"],
            StoreCommerce = new StoreCommerceOptions { MerchandisingStoreId = second },
        });
        options.PostgreSQL.ConnectionReferences["Tenant:beta"] = "Host=127.0.0.1;Database=tooba_beta";

        var registry = PlatformOptionsValidator.BuildRegistry(options);
        Assert.Equal(first, registry.Hosts["alpha.localhost"].StoreCommerce.MerchandisingStoreId);
        Assert.Equal(first, registry.Hosts["alias.localhost"].StoreCommerce.MerchandisingStoreId);
        Assert.Equal(second, registry.Hosts["beta.localhost"].StoreCommerce.MerchandisingStoreId);
        Assert.NotEqual(registry.Hosts["alpha.localhost"].ConnectionReference, registry.Hosts["beta.localhost"].ConnectionReference);
        options.SingleStore.Tenants[1].StoreCommerce!.MerchandisingStoreId = Guid.Empty;
        Assert.False(new PlatformOptionsValidator().Validate(null, options).Succeeded);
    }

    [Fact]
    public void Production_singlestore_rejects_active_tenant_missing_currency()
    {
        var options = SampleSingleStore();
        options.SingleStore.Tenants[0].DefaultMarketReference = null;
        options.SingleStore.Tenants[0].StoreCommerce = new StoreCommerceOptions
        {
            Market = "IR",
            SalesChannel = "Marketplace",
        };

        var result = Production(environment => new PlatformOptionsValidator(environment)).Validate(null, options);

        Assert.False(result.Succeeded);
        Assert.Contains("Currency", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Production_singlestore_rejects_active_tenant_missing_sales_channel()
    {
        var options = SampleSingleStore();
        options.SingleStore.Tenants[0].StoreCommerce = new StoreCommerceOptions
        {
            DefaultCurrency = "IRR",
        };

        var result = Production(environment => new PlatformOptionsValidator(environment)).Validate(null, options);

        Assert.False(result.Succeeded);
        Assert.Contains("SalesChannel", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Production_singlestore_rejects_invalid_sales_channel()
    {
        var options = SampleSingleStore();
        options.SingleStore.Tenants[0].StoreCommerce = new StoreCommerceOptions
        {
            DefaultCurrency = "IRR",
            SalesChannel = "Marketplce",
        };

        var result = Production(environment => new PlatformOptionsValidator(environment)).Validate(null, options);

        Assert.False(result.Succeeded);
        Assert.Contains("SalesChannel", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Production_singlestore_accepts_market_from_default_reference()
    {
        var options = SampleSingleStore();
        options.SingleStore.Tenants[0].StoreCommerce = new StoreCommerceOptions
        {
            DefaultCurrency = "IRR",
            SalesChannel = "Marketplace",
        };

        var result = Production(environment => new PlatformOptionsValidator(environment)).Validate(null, options);

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    [Fact]
    public void Production_singlestore_disabled_tenant_without_store_commerce_does_not_block_startup()
    {
        var options = SampleSingleStore();
        options.SingleStore.Tenants[0].StoreCommerce = new StoreCommerceOptions
        {
            DefaultCurrency = "IRR",
            SalesChannel = "Marketplace",
        };
        options.SingleStore.Tenants.Add(new TenantRecordOptions
        {
            TenantId = "store-disabled",
            Status = "Disabled",
            ConnectionReference = "tenant-disabled",
            Hosts = ["disabled.localhost"],
        });
        options.PostgreSQL.ConnectionReferences["tenant-disabled"] = "Host=127.0.0.1;Database=tooba_disabled";

        var result = Production(environment => new PlatformOptionsValidator(environment)).Validate(null, options);

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    /// <summary>
    /// اعتبارسنج fail-fast زمینهٔ تجارت را مستقل از اتصال‌ها اثبات می‌کند: یک Tenant فعال بدون Currency بازار معتبر دارد.
    /// </summary>
    [Fact]
    public void Production_singlestore_store_commerce_validation_is_independent_of_market()
    {
        var options = SampleSingleStore();
        options.SingleStore.Tenants[0].StoreCommerce = new StoreCommerceOptions
        {
            Market = "IR",
            SalesChannel = "Marketplace",
        };

        var result = Production(environment => new PlatformOptionsValidator(environment)).Validate(null, options);

        Assert.False(result.Succeeded);
        Assert.Contains("Currency", result.FailureMessage, StringComparison.Ordinal);
    }

    /// <summary>
    /// اعتبارسنج production-aware را با محیط ساختگی Production می‌سازد.
    /// </summary>
    private static PlatformOptionsValidator Production(
        Func<FakeHostEnvironment, PlatformOptionsValidator> factory) =>
        factory(new FakeHostEnvironment("Production"));

    /// <summary>
    /// محیط Host ساختگی برای تست fail-fast تولید.
    /// </summary>
    private sealed class FakeHostEnvironment : IHostEnvironment
    {
        public FakeHostEnvironment(string environmentName) => EnvironmentName = environmentName;

        public string EnvironmentName { get; set; }
        public string ApplicationName { get; set; } = "Tooba.Host.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    /// <summary>
    /// نمونهٔ حداقل Single-Store برای تست اعتبارسنجی، نه control plane تولید.
    /// </summary>
    private static ToobaPlatformOptions SampleSingleStore() => new()
    {
        Edition = "SingleStore",
        SingleStore = new SingleStoreOptions
        {
            Tenants =
            [
                new TenantRecordOptions
                {
                    TenantId = "store-alpha",
                    ConnectionReference = "Tenant:alpha",
                    DefaultMarketReference = "IR",
                    Hosts = ["alpha.localhost"],
                },
            ],
        },
        PostgreSQL = new PostgreSqlOptions
        {
            ConnectionReferences =
            {
                ["Tenant:alpha"] = "Host=127.0.0.1;Database=tooba_alpha",
            },
        },
    };

    /// <summary>
    /// نمونهٔ حداقل Marketplace با StoreCommerce کامل برای تست اعتبارسنجی تولید.
    /// </summary>
    private static ToobaPlatformOptions SampleMarketplace() => new()
    {
        Edition = "Marketplace",
        DeploymentId = "test-marketplace",
        Marketplace = new MarketplaceOptions { ConnectionReference = "marketplace" },
        StoreCommerce = new StoreCommerceOptions
        {
            Market = "IR",
            DefaultCurrency = "IRR",
            SalesChannel = "Marketplace",
        },
        PostgreSQL = new PostgreSqlOptions
        {
            ConnectionReferences =
            {
                ["marketplace"] = "Host=127.0.0.1;Database=tooba_marketplace",
            },
        },
    };
}

/// <summary>
/// رفتار fail-closed Single-Store در برابر Host ناشناخته و تمایز Marketplace.
/// </summary>
public sealed class TenantResolutionTests
{
    [Fact]
    public async Task SingleStore_unknown_host_fails_closed()
    {
        await using var factory = new SingleStoreFactory();
        var client = factory.CreateClient();
        var response = await client.GetAsync("/__platform-commerce");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("platform.resolution.failed", json.GetProperty("errorCode").GetString());
        Assert.True(json.TryGetProperty("traceId", out _));
        var body = json.ToString();
        Assert.DoesNotContain("Password", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ConnectionString", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SingleStore_known_host_resolves_tenant_not_hostname()
    {
        await using var factory = new SingleStoreFactory();
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/__platform-commerce");
        request.Headers.Host = "ALPHA.LOCALHOST:5088";
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SingleStore", json.GetProperty("edition").GetString());
        Assert.Equal("store-alpha", json.GetProperty("tenantId").GetString());
        Assert.Equal("tenant-alpha", json.GetProperty("connectionReference").GetString());
        Assert.Equal("alpha.localhost", json.GetProperty("resolvedHost").GetString());
        Assert.NotEqual("ALPHA.LOCALHOST:5088", json.GetProperty("tenantId").GetString());
    }

    [Fact]
    public async Task SingleStore_disabled_tenant_fails_closed()
    {
        await using var factory = new SingleStoreFactory();
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/__platform-commerce");
        request.Headers.Host = "disabled.localhost";
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("platform.resolution.failed", json.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Tenant_a_never_receives_tenant_b_connection()
    {
        await using var factory = new SingleStoreFactory();
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/__platform-commerce");
        request.Headers.Host = "alpha.localhost";
        var json = await (await client.SendAsync(request)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("tenant-alpha", json.GetProperty("connectionReference").GetString());
        Assert.NotEqual("tenant-bravo", json.GetProperty("connectionReference").GetString());
    }

    [Fact]
    public async Task Marketplace_does_not_lookup_host_for_database()
    {
        await using var factory = new MarketplaceFactory();
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/__platform-commerce");
        request.Headers.Host = "unknown.example";
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Marketplace", json.GetProperty("edition").GetString());
        Assert.Equal("marketplace", json.GetProperty("connectionReference").GetString());
        Assert.True(!json.TryGetProperty("tenantId", out var tenantId) || tenantId.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined);
    }

    [Fact]
    public async Task Health_and_ready_skip_tenant_resolution()
    {
        await using var factory = new SingleStoreFactory();
        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/ready")).StatusCode);
    }

    /// <summary>
    /// Host تست با دو Tenant جدا و اتصال‌های متمایز.
    /// </summary>
    private sealed class SingleStoreFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Tooba:Edition"] = "SingleStore",
                    ["Tooba:DeploymentId"] = "test-singlestore",
                    ["Tooba:Marketplace:ConnectionReference"] = "",
                    ["Tooba:SingleStore:Tenants:0:TenantId"] = "store-alpha",
                    ["Tooba:SingleStore:Tenants:0:Status"] = "Active",
                    ["Tooba:SingleStore:Tenants:0:ConnectionReference"] = "tenant-alpha",
                    ["Tooba:SingleStore:Tenants:0:Hosts:0"] = "alpha.localhost",
                    ["Tooba:SingleStore:Tenants:1:TenantId"] = "store-bravo",
                    ["Tooba:SingleStore:Tenants:1:Status"] = "Active",
                    ["Tooba:SingleStore:Tenants:1:ConnectionReference"] = "tenant-bravo",
                    ["Tooba:SingleStore:Tenants:1:Hosts:0"] = "bravo.localhost",
                    ["Tooba:SingleStore:Tenants:2:TenantId"] = "store-disabled",
                    ["Tooba:SingleStore:Tenants:2:Status"] = "Disabled",
                    ["Tooba:SingleStore:Tenants:2:ConnectionReference"] = "tenant-disabled",
                    ["Tooba:SingleStore:Tenants:2:Hosts:0"] = "disabled.localhost",
                    ["Tooba:PostgreSQL:ConnectionReferences:tenant-alpha"] = "Host=127.0.0.1;Username=tooba;Password=dev-placeholder;Database=tooba_alpha",
                    ["Tooba:PostgreSQL:ConnectionReferences:tenant-bravo"] = "Host=127.0.0.1;Username=tooba;Password=dev-placeholder;Database=tooba_bravo",
                    ["Tooba:PostgreSQL:ConnectionReferences:tenant-disabled"] = "Host=127.0.0.1;Username=tooba;Password=dev-placeholder;Database=tooba_disabled",
                    ["Tooba:Outbox:Enabled"] = "false",
                });
            });
        }
    }

    /// <summary>
    /// Host تست Marketplace بدون lookup فروشگاه از Host.
    /// </summary>
    private sealed class MarketplaceFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Tooba:Edition"] = "Marketplace",
                    ["Tooba:DeploymentId"] = "test-marketplace",
                    ["Tooba:Marketplace:ConnectionReference"] = "marketplace",
                    ["Tooba:PostgreSQL:ConnectionReferences:marketplace"] = "Host=127.0.0.1;Username=tooba;Password=dev-placeholder;Database=tooba_marketplace",
                    ["Tooba:Outbox:Enabled"] = "false",
                });
            });
        }
    }
}

/// <summary>
/// Fail-closed edition/connection paths via ControlPlaneRegistry test doubles.
/// </summary>
public sealed class TenantResolutionPlatformErrorTests
{
    [Fact]
    public async Task Unset_edition_returns_503_platform_edition_unconfigured()
    {
        await using var factory = new RegistryOverrideFactory(new ControlPlaneRegistry
        {
            Edition = ToobaEdition.Unset,
            DeploymentId = "test-unset",
            MarketplaceConnectionReference = null,
            Hosts = new Dictionary<string, TenantRecord>(StringComparer.Ordinal),
            Tenants = new Dictionary<string, TenantRecord>(StringComparer.Ordinal),
        });
        var client = factory.CreateClient();
        var response = await client.GetAsync("/__platform-commerce");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(503, json.GetProperty("status").GetInt32());
        Assert.Equal("platform.edition.unconfigured", json.GetProperty("errorCode").GetString());
        Assert.True(json.TryGetProperty("traceId", out _));
        Assert.False(json.TryGetProperty("detail", out _));
    }

    [Fact]
    public async Task Marketplace_missing_connection_returns_503_platform_connection_unconfigured()
    {
        await using var factory = new RegistryOverrideFactory(new ControlPlaneRegistry
        {
            Edition = ToobaEdition.Marketplace,
            DeploymentId = "test-marketplace-null-conn",
            MarketplaceConnectionReference = null,
            Hosts = new Dictionary<string, TenantRecord>(StringComparer.Ordinal),
            Tenants = new Dictionary<string, TenantRecord>(StringComparer.Ordinal),
        });
        var client = factory.CreateClient();
        var response = await client.GetAsync("/__platform-commerce");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(503, json.GetProperty("status").GetInt32());
        Assert.Equal("platform.connection.unconfigured", json.GetProperty("errorCode").GetString());
        Assert.True(json.TryGetProperty("traceId", out _));
    }

    private sealed class RegistryOverrideFactory : WebApplicationFactory<Program>
    {
        private readonly ControlPlaneRegistry _registry;

        public RegistryOverrideFactory(ControlPlaneRegistry registry) => _registry = registry;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Tooba:Edition"] = "SingleStore",
                    ["Tooba:DeploymentId"] = "placeholder",
                    ["Tooba:SingleStore:Tenants:0:TenantId"] = "store-alpha",
                    ["Tooba:SingleStore:Tenants:0:Status"] = "Active",
                    ["Tooba:SingleStore:Tenants:0:ConnectionReference"] = "tenant-alpha",
                    ["Tooba:SingleStore:Tenants:0:Hosts:0"] = "alpha.localhost",
                    ["Tooba:PostgreSQL:ConnectionReferences:tenant-alpha"] =
                        "Host=127.0.0.1;Username=tooba;Password=dev-placeholder;Database=tooba_alpha",
                    ["Tooba:Outbox:Enabled"] = "false",
                });
            });
            builder.ConfigureTestServices(services =>
            {
                var prior = services.Where(d => d.ServiceType == typeof(ControlPlaneRegistry)).ToList();
                foreach (var d in prior)
                    services.Remove(d);
                services.AddSingleton(_registry);
            });
        }
    }
}
