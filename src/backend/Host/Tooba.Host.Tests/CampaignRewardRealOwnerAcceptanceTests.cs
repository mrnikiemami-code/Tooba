using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts.Errors;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Host.Tests;

/// <summary>One opt-in, read-only S13 real-owner witness. The owner supplies actual DEV cart,
/// user, seller and active/superseded revision IDs from the approved authoring fixture.
/// No new data, substituted owner gateway, or product endpoint is introduced by this test.</summary>
[Collection("PostgresSerial")]
public sealed class CampaignRewardRealOwnerAcceptanceTests
{
    [SkippableFact]
    public async Task Marketplace_real_owner_reward_isolation_and_current_revision()
    {
        Skip.If(Environment.GetEnvironmentVariable("TOOBA_S13_OWNER_OPT_IN") != "CONFIRMED_DEV",
            "Requires the explicitly approved real Marketplace DEV witness.");
        Assert.Equal("1", Environment.GetEnvironmentVariable("TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP"));
        Assert.NotEqual("1", Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH"));

        var store = Id("TOOBA_S13_OWNER_STORE_ID");
        var a = Witness.Read("A");
        var b = Witness.Read("B");
        var stale = Id("TOOBA_S13_OWNER_A_OLD_REVISION");
        Assert.NotEqual(a.Cart, b.Cart);
        Assert.NotEqual(a.User, b.User);
        Assert.NotEqual(a.Seller, b.Seller);
        Assert.NotEqual(a.Revision, b.Revision);
        Assert.NotEqual(a.Revision, stale);
        Assert.NotEqual(b.Revision, stale);

        var connection = await VerifyTargetAsync();
        await using var factory = new RealOwnerFactory(connection, store);
        await ReadAndCheckAsync(factory, a, b.Revision, stale);
        await ReadAndCheckAsync(factory, b, a.Revision, stale);
        await CheckMerchandisingScopeAsync(factory);

        await using var wrongScope = factory.Services.CreateAsyncScope();
        Bind(wrongScope.ServiceProvider, store);
        var reader = wrongScope.ServiceProvider.GetRequiredService<ICampaignRewardBatchReader>();
        var denied = await Assert.ThrowsAsync<SemanticException>(() =>
            reader.ReadAsync(a.Cart, b.User, null, null, default));
        Assert.Contains(denied.Error.Code, new[] { CartErrorCodes.Missing, CartErrorCodes.AccessDenied });
    }

    private static async Task ReadAndCheckAsync(RealOwnerFactory factory, Witness expected, Guid foreign, Guid stale)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        Bind(scope.ServiceProvider, factory.StoreId);
        var reader = scope.ServiceProvider.GetRequiredService<ICampaignRewardBatchReader>();
        var result = await reader.ReadAsync(expected.Cart, expected.User, null, null, default);
        var candidate = Assert.Single(result.Candidates.Where(c => c.Eligibility.RevisionId == expected.Revision));
        Assert.True(candidate.Eligibility.Eligible == true);
        Assert.NotNull(candidate.Terms);
        Assert.Equal(expected.Revision, candidate.Terms!.RevisionId);
        Assert.Equal<Guid?>(expected.Seller, candidate.Terms.SellerPartyId);
        Assert.False(string.IsNullOrWhiteSpace(candidate.PayloadHash));
        var proposal = Assert.Single(candidate.GoodsProposals ?? []);
        Assert.Equal(CampaignRewardGoodsStatus.Calculated, proposal.Status);
        Assert.Equal(expected.DiscountMinor, proposal.Calculation!.DiscountMinor);
        Assert.True(proposal.RequiresComposition);
        Assert.DoesNotContain(result.Candidates, c =>
            (c.Eligibility.RevisionId == foreign || c.Eligibility.RevisionId == stale)
            && (c.Eligibility.Eligible == true || c.Terms is not null));
    }

    private static async Task CheckMerchandisingScopeAsync(RealOwnerFactory factory)
    {
        var campaign = Id("TOOBA_S13_OWNER_MERCH_CAMPAIGN");
        var offer = Id("TOOBA_S13_OWNER_MERCH_OFFER");
        var expected = decimal.Parse(Env("TOOBA_S13_OWNER_MERCH_PRICE"),
            System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(expected > 0);
        var at = DateTimeOffset.UtcNow;
        await using var allowed = factory.Services.CreateAsyncScope();
        Bind(allowed.ServiceProvider, factory.StoreId);
        var authority = allowed.ServiceProvider.GetRequiredService<ICampaignCartPriceAuthority>();
        var price = await authority.TryResolveEligibleCampaignPriceAsync(campaign, offer,
            "IR", SalesChannel.Marketplace, "IRR", at, default);
        Assert.NotNull(price);
        Assert.Equal(expected, price!.Amount);
        Assert.Equal(offer, price.OfferId);

        await using var missingStore = factory.Services.CreateAsyncScope();
        Bind(missingStore.ServiceProvider, Guid.Empty);
        var denied = await missingStore.ServiceProvider.GetRequiredService<ICampaignCartPriceAuthority>()
            .TryResolveEligibleCampaignPriceAsync(campaign, offer,
                "IR", SalesChannel.Marketplace, "IRR", at, default);
        Assert.Null(denied);
    }

    private static void Bind(IServiceProvider provider, Guid store)
    {
        provider.GetRequiredService<ICommerceContextAssigner>().Assign(
            new CommerceContext(new EditionContext(ToobaEdition.Marketplace, "dev-marketplace"),
                null, new ConnectionReference("marketplace"), "s13-real-owner"));
        provider.GetRequiredService<IStoreCommerceContextAssigner>().Assign(
            new StoreCommerceContext("IR", "IRR", "Marketplace")
            { AllowedMarkets = ["IR"], MerchandisingStoreId = store });
    }

    private sealed record Witness(Guid Cart, Guid User, Guid Seller, Guid Revision, long DiscountMinor)
    {
        internal static Witness Read(string lane)
        {
            var prefix = "TOOBA_S13_OWNER_" + lane + "_";
            var discount = long.Parse(Env(prefix + "DISCOUNT_MINOR"), System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(discount > 0);
            return new(Id(prefix + "CART"), Id(prefix + "USER"), Id(prefix + "SELLER"),
                Id(prefix + "REVISION"), discount);
        }
    }

    private static string Env(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value :
            throw new InvalidOperationException("Missing owner-approved DEV witness setting: " + name);

    private static Guid Id(string name)
    {
        var id = Guid.Parse(Env(name));
        Assert.NotEqual(Guid.Empty, id);
        return id;
    }

    private static async Task<string> VerifyTargetAsync()
    {
        var cs = new NpgsqlConnectionStringBuilder(Env("TOOBA_S13_OWNER_CONNECTION"));
        Assert.Equal("tooba_marketplace", cs.Database);
        Assert.True(cs.Host is "127.0.0.1" or "localhost" or "::1");
        Assert.Equal(int.Parse(Env("TOOBA_S13_OWNER_PG_PORT"),
            System.Globalization.CultureInfo.InvariantCulture), cs.Port);
        cs.Pooling = false;
        cs.ApplicationName = "tooba-s13-real-owner";
        cs["Options"] = "-c default_transaction_read_only=on";
        await using var connection = new NpgsqlConnection(cs.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT current_database(), current_setting('transaction_read_only'),
                   system_identifier::text,
                   (SELECT oid::text FROM pg_database WHERE datname=current_database())
            FROM pg_control_system()
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("tooba_marketplace", reader.GetString(0));
        Assert.Equal("on", reader.GetString(1));
        Assert.Equal(Env("TOOBA_S13_OWNER_SYSTEM_ID"), reader.GetString(2));
        Assert.Equal(Env("TOOBA_S13_OWNER_DB_OID"), reader.GetString(3));
        return cs.ConnectionString;
    }

    private sealed class RealOwnerFactory(string connection, Guid storeId) : WebApplicationFactory<Program>
    {
        internal Guid StoreId { get; } = storeId;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(Environments.Development);
            builder.ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Tooba:Edition"] = "Marketplace",
                ["Tooba:DeploymentId"] = "dev-marketplace",
                ["Tooba:Marketplace:ConnectionReference"] = "marketplace",
                ["Tooba:PostgreSQL:ConnectionReferences:marketplace"] = connection,
                ["Tooba:StoreCommerce:Market"] = "IR",
                ["Tooba:StoreCommerce:AllowedMarkets:0"] = "IR",
                ["Tooba:StoreCommerce:DefaultCurrency"] = "IRR",
                ["Tooba:StoreCommerce:SalesChannel"] = "Marketplace",
                ["Tooba:StoreCommerce:MerchandisingStoreId"] = StoreId.ToString("D"),
                ["Tooba:Authorization:Mode"] = "InMemory",
                ["Tooba:Authorization:ApplySchemaOnStartup"] = "false",
                ["Tooba:Outbox:Enabled"] = "false",
                ["Tooba:Messaging:Enabled"] = "false",
                ["Tooba:CartExpiry:Enabled"] = "false",
                ["Tooba:PaymentReconciliation:Enabled"] = "false",
                ["CustomerAudience:Bulk:Maintenance:Enabled"] = "false",
                ["Payment:Mode"] = "Sandbox"
            }));
            builder.ConfigureTestServices(services =>
            {
                // Disable background writes only. The reward/cart/owner readers remain real DI.
                foreach (var registration in services.Where(d => d.ServiceType == typeof(IHostedService)
                    && d.ImplementationType?.FullName != "Microsoft.AspNetCore.Hosting.GenericWebHostService").ToArray())
                    services.Remove(registration);
            });
        }
    }
}
