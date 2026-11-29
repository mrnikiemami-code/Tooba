// Test-only CLI. No web host, no migration, no new database, no raw SQL writes.
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Observability.Tracing;
using Tooba.Persistence;
using Tooba.Offer.Infrastructure.DependencyInjection;
using Tooba.Tax.Infrastructure.DependencyInjection;
using Tooba.Tax.Contracts.Ports;
using Tooba.Tax.Contracts.Dtos;
using Tooba.Promotion.Infrastructure.DependencyInjection;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Merchandising.Ports;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Inventory.Infrastructure.DependencyInjection;
using Tooba.Inventory.Application.Ports;
using Tooba.Catalog.Infrastructure;

if (Environment.GetEnvironmentVariable("TB296_DEV_VERIFIED") != "1"
    || Environment.GetEnvironmentVariable("TB296_DEV_EDITION") != "SingleStore")
    throw new InvalidOperationException("Verified existing SingleStore DEV and backup required.");
if (args.Length < 4 || !Guid.TryParse(args[1], out var offerId) || offerId == Guid.Empty
    || !args[2].StartsWith("TB296-FINAL-", StringComparison.Ordinal)
    || !Guid.TryParse(args[3], out var sellerId) || sellerId == Guid.Empty)
    throw new InvalidOperationException("Expected command, exact Offer ID, synthetic SKU, seller ID.");
var mode = args[0];
var sku = args[2];
var connection = new NpgsqlConnectionStringBuilder(
    Environment.GetEnvironmentVariable("TB296_DEV_CONNECTION")
        ?? throw new InvalidOperationException("Set the verified DEV connection without printing it."));
if (connection.Database != "tooba_alpha")
    throw new InvalidOperationException("Refusing any database other than tooba_alpha.");
connection.Enlist = false;
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
var ct = timeout.Token;
await using var db = new NpgsqlConnection(connection.ConnectionString);
await db.OpenAsync(ct);
await using (var check = new NpgsqlCommand("""
    SELECT current_database() = 'tooba_alpha' AND NOT pg_is_in_recovery()
      AND EXISTS (SELECT 1 FROM offer.offers o JOIN offer.reference_fences f ON f.offer_id=o.offer_id
        WHERE o.offer_id=@offer AND o.seller_party_id=@seller AND o.seller_sku=@sku
          AND f.coverage_epoch=2 AND f.deleted_at IS NULL)
    """, db))
{
    check.Parameters.AddWithValue("offer", offerId);
    check.Parameters.AddWithValue("seller", sellerId);
    check.Parameters.AddWithValue("sku", sku);
    if (await check.ExecuteScalarAsync(ct) is not true)
        throw new InvalidOperationException("Exact live epoch-2 synthetic identity not found in DEV.");
}

var environment = new FixtureEnvironment();
var configuration = new ConfigurationBuilder().Build();
var services = new ServiceCollection();
services.AddLogging();
services.AddHttpContextAccessor();
services.AddSingleton<IConfiguration>(configuration);
services.AddSingleton<IHostEnvironment>(environment);
services.AddSingleton<ICurrentCommerceContext>(new FixtureCommerce());
services.AddSingleton<IDatabaseConnectionResolver>(new FixtureConnection(connection.ConnectionString));
services.AddSingleton<IClock, SystemUtcClock>();
services.AddSingleton<IIdGenerator, UuidV7IdGenerator>();
services.AddSingleton<IModuleCallTracer, ModuleCallTracer>();
services.AddSingleton<IIntegrationEventSerializer, JsonIntegrationEventSerializer>();
services.AddScoped<OutboxSaveChangesInterceptor>();
// Use the production module registrations, including the real durable admission interceptor.
new OfferModule().AddServices(services, configuration, environment);
new TaxModule().AddServices(services, configuration, environment);
new PromotionModule().AddServices(services, configuration, environment);
if (mode is "reserve" or "consume")
{
    new CatalogModule().AddServices(services, configuration, environment);
    new InventoryModule().AddServices(services, configuration, environment);
}
await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
var sp = scope.ServiceProvider;
switch (mode)
{
    case "tax":
    {
        // The existing WorkspaceDemoMarketplaceSeed defines standard / IR-NAT / IR.
        // Never create a tax category/rule or change a real rate for the test.
        var queries = sp.GetRequiredService<ITaxQueryGateway>();
        var category = await queries.FindCategoryByCodesAsync(["standard"], ct)
            ?? throw new InvalidOperationException("Existing standard category missing.");
        if (!await queries.HasActiveRuleAsync(category.CategoryId, "IR-NAT", "IR", ct))
            throw new InvalidOperationException("Existing active DEV tax rule missing.");
        if ((await queries.ListClassificationsByOfferIdsAsync([offerId], ct)).Count != 0)
            throw new InvalidOperationException("Refusing to replace a classification.");
        var seed = sp.GetRequiredService<ITaxDevelopmentSeedGateway>();
        var result = await seed.EnsureDevelopmentOfferCategoryAsync(
            new EnsureDevelopmentOfferCategory(offerId, category.Code, category.DisplayName), ct);
        if (!result.IsSuccess) throw new InvalidOperationException("Tax owner refused fixture.");
        var calculated = await sp.GetRequiredService<ITaxCalculator>().CalculateAsync(
            new TaxCalculationRequest(offerId, "IR-NAT", "IR", "IRR", 100000m, 1m,
                DateTimeOffset.UtcNow, null, false, null), ct);
        if (calculated.Outcome is not (TaxOutcome.Taxable or TaxOutcome.Exempt or TaxOutcome.ZeroRated))
            throw new InvalidOperationException("Existing rule does not apply.");
        Console.WriteLine($"TAX_FIXTURE {offerId} {category.CategoryId} {calculated.Outcome}");
        break;
    }
    case "promotion":
    {
        var promotion = await sp.GetRequiredService<IPromotionDirectory>().CreateAsync(
            name: sku, priority: 100, effectiveFrom: DateTimeOffset.UtcNow,
            effectiveTo: DateTimeOffset.UtcNow.AddHours(1), stackingPolicy: PromotionStackingPolicy.Exclusive,
            discountKind: PromotionDiscountKind.PercentageOff, percentageRate: 0.05m, fixedAmount: 0m,
            fixedAmountCurrency: null, couponCode: null, offerId: offerId, catalogVariantId: null,
            categoryId: null, sellerPartyId: sellerId, market: null, salesChannel: null, currency: null,
            customerPartyId: null, organizationPartyId: null, minimumQuantity: null, minimumSubtotal: null,
            cancellationToken: ct);
        Console.WriteLine($"PROMOTION_FIXTURE {promotion.PromotionId}");
        break;
    }
    case "member":
    {
        if (args.Length != 5 || !Guid.TryParse(args[4], out var campaignId))
            throw new InvalidOperationException("Exact synthetic campaign ID required.");
        await using var campaign = new NpgsqlCommand("""
            SELECT c.store_id FROM promotion.merchandising_campaigns c
            WHERE c.id=@campaign AND EXISTS (
                SELECT 1 FROM promotion.merchandising_campaign_translations t
                WHERE t.campaign_id=c.id AND t.title=@title)
            """, db);
        campaign.Parameters.AddWithValue("campaign", campaignId);
        campaign.Parameters.AddWithValue("title", sku + "-campaign");
        if (await campaign.ExecuteScalarAsync(ct) is not Guid storeId)
            throw new InvalidOperationException("Synthetic campaign not found.");
        var member = await sp.GetRequiredService<IMerchandisingCampaignDirectory>()
            .AddOfferAsync(campaignId, offerId, 10, storeId, ct);
        Console.WriteLine($"MEMBER_FIXTURE {member.MembershipId}");
        break;
    }
    case "reserve":
    {
        if (args.Length != 5 || !Guid.TryParse(args[4], out var stockId))
            throw new InvalidOperationException("Exact synthetic stock position required.");
        await using var stock = new NpgsqlCommand(
            "SELECT EXISTS(SELECT 1 FROM inventory.stock_positions WHERE stock_item_id=@stock AND offer_id=@offer)", db);
        stock.Parameters.AddWithValue("stock", stockId);
        stock.Parameters.AddWithValue("offer", offerId);
        if (await stock.ExecuteScalarAsync(ct) is not true)
            throw new InvalidOperationException("Stock does not belong to fixture.");
        var receipt = await sp.GetRequiredService<IInventoryDirectory>().ReserveAsync(
            stockId, 1m, sku, sku + ":reserve", DateTimeOffset.UtcNow.AddMinutes(30), ct);
        Console.WriteLine($"RESERVATION_FIXTURE {receipt.ReservationId}");
        break;
    }
    case "consume":
    {
        if (args.Length != 5 || !Guid.TryParse(args[4], out var reservationId))
            throw new InvalidOperationException("Exact synthetic reservation required.");
        await using var hold = new NpgsqlCommand("""
            SELECT EXISTS(SELECT 1 FROM inventory.reservations r
              JOIN inventory.stock_positions s ON s.stock_item_id=r.stock_item_id
              WHERE r.reservation_id=@reservation AND s.offer_id=@offer AND r.external_reference=@sku)
            """, db);
        hold.Parameters.AddWithValue("reservation", reservationId);
        hold.Parameters.AddWithValue("offer", offerId);
        hold.Parameters.AddWithValue("sku", sku);
        if (await hold.ExecuteScalarAsync(ct) is not true)
            throw new InvalidOperationException("Reservation does not belong to fixture.");
        await sp.GetRequiredService<IInventoryDirectory>().ConsumeAsync(reservationId, ct);
        Console.WriteLine($"CONSUMPTION_FIXTURE {reservationId}");
        break;
    }
    default: throw new InvalidOperationException("Unknown fixture mode.");
}

sealed class FixtureCommerce : ICurrentCommerceContext
{
    public CommerceContext? Current { get; } = new(
        new EditionContext(ToobaEdition.SingleStore, "dev-singlestore"),
        new TenantContext(new TenantId("store-alpha"), TenantStatus.Active,
            new ConnectionReference("tenant-alpha"), null, null, "IR", "localhost", null),
        new ConnectionReference("tenant-alpha"), "tb296-fixture");
}
sealed class FixtureConnection(string value) : IDatabaseConnectionResolver
{
    public string Resolve(ConnectionReference reference) => reference.Value == "tenant-alpha"
        ? value : throw new InvalidOperationException("Unexpected connection reference.");
}
sealed class FixtureEnvironment : IHostEnvironment
{
    public string ApplicationName { get; set; } = "TB296.FixtureTool";
    public string EnvironmentName { get; set; } = Environments.Development;
    public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
