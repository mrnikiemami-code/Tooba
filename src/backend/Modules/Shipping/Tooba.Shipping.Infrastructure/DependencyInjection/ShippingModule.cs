using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tooba.BuildingBlocks;
using Tooba.Persistence;
using Tooba.ModuleContracts;
using Tooba.Shipping.Application.Packaging.Ports;
using Tooba.Shipping.Application.Authoring.Ports;
using Tooba.Shipping.Application.Carriers.Ports;
using Tooba.Shipping.Application.Rates.Ports;
using Tooba.Shipping.Application.Scheduling.Ports;
using Tooba.Shipping.Contracts.Authoring;
using Tooba.Shipping.Contracts.Packaging;
using Tooba.Shipping.Contracts.Rates;
using Tooba.Shipping.Contracts.Scheduling;
using Tooba.Shipping.Contracts.Operations;
using Tooba.Shipping.Infrastructure.Operations;
using Tooba.Shipping.Infrastructure.Authoring;
using Tooba.Shipping.Infrastructure.Carriers;
using Tooba.Shipping.Infrastructure.Carriers.Tipax;
using Tooba.Shipping.Infrastructure.Packaging;
using Tooba.Shipping.Infrastructure.Persistence;
using Tooba.Shipping.Infrastructure.Rates;
using Tooba.Shipping.Infrastructure.Scheduling;

namespace Tooba.Shipping.Infrastructure.DependencyInjection;

/// <summary>
/// ریشهٔ ترکیب ماژول Shipping. در این Task عمداً <b>به Host وصل نشده است</b>.
/// </summary>
/// <remarks>
/// <para>
/// <b>What exists.</b> The module owns one <see cref="ShippingDbContext"/> (its own <c>shipping</c> schema),
/// its own authoring write paths (admin authoring directories plus the D3 draft/region-group aggregate)
/// and read-only Contracts seams such as <see cref="IShippingRateQuoteLookup"/>. No quote, order or
/// financial row is written here: the writes are limited to Shipping-owned authoring configuration.
/// </para>
/// <para>
/// <b>How it is composed.</b> The Host's <c>ToobaModuleComposition</c> registers an explicit,
/// hand-maintained module list and instantiates this class once there; the Shipping HTTP surface is
/// mapped separately by <c>ShippingEndpointModule</c> in <c>Tooba.Shipping.Endpoints</c>. This class
/// therefore only registers module-owned data seams and never route composition.
/// </para>
/// <para>
/// <b>No schema migrator is registered.</b> Consistent with
/// <c>GeographyModule</c>/<c>SHIPPING-GEOGRAPHY-MODULE-COMPOSITION-044</c>: the running Development Host
/// executes <em>every</em> registered <c>IModuleSchemaMigrator</c> at startup, so registering one here
/// would emit <c>CREATE SCHEMA/TABLE</c> DDL against the Tooba development database. Shipping migrations
/// under <c>Persistence/Migrations</c> are applied only by the CLI migration runner
/// (<c>Tooba.MigrationRunner</c>), never at Host startup; the Host hook stays <b>off</b>.
/// </para>
/// </remarks>
public sealed class ShippingModule : IToobaModule
{
    /// <inheritdoc />
    public string Name => "Shipping";

    /// <inheritdoc />
    public void AddServices(
        IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        // Carrier plug-ins are resolved by an opaque provider code. Tipax is the first adapter; Checkout and
        // Shipping never switch on Tipax types, so another provider is one registration plus one adapter.
        // The Tipax adapter is fail-closed and performs no network call until its private configuration section
        // is explicitly enabled and complete. Existing Manual/Free behavior is unchanged.
        services.Configure<TipaxV4Options>(configuration.GetSection(TipaxV4Options.SectionName));
        var keys = Path.Combine(environment.ContentRootPath, "App_Data", "dataprotection-keys");
        var applicationName = "Tooba";
        if (environment.IsDevelopment() && configuration["Tooba:Edition"] == "Marketplace"
            && Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH") == "1")
        {
            keys = Path.Combine(environment.ContentRootPath, "App_Data", "marketplace", "dataprotection-keys");
            applicationName = "Tooba.Dev.Marketplace";
        }
        Directory.CreateDirectory(keys);
        services.AddDataProtection()
            .SetApplicationName(applicationName)
            .PersistKeysToFileSystem(new DirectoryInfo(keys));
        services.AddHttpClient("Shipping.Tipax.Auth");
        services.AddHttpClient("Shipping.Tipax.Api");
        services.AddSingleton<TipaxV4TokenSource>();
        services.AddSingleton<TipaxV4AccountTokenSource>();
        services.AddScoped<TipaxV4AccountClient>();
        services.AddScoped<IShippingCarrierSecretStore, ShippingCarrierSecretStore>();
        services.AddScoped<IShippingCarrierAccountDirectory, ShippingCarrierAccountDirectory>();
        services.AddScoped<ICarrierRateProvider, TipaxV4RateProvider>();
        services.AddScoped<ICarrierRateProviderRegistry, CarrierRateProviderRegistry>();
        services.AddScoped<ICarrierShipmentProvider, TipaxV4ShipmentProvider>();
        services.AddScoped<ICarrierShipmentProviderRegistry, CarrierShipmentProviderRegistry>();
        services.AddScoped<IShippingCarrierExecutionReadiness, ShippingCarrierExecutionReadiness>();
        services.AddScoped<IShippingCarrierShipmentOperations, ShippingCarrierShipmentDirectory>();
        services.AddScoped<IShippingRateQuoteLookup, ShippingRateQuoteLookup>();
        // TB-216: the captured-revision Contracts edge. It reads ONE exact owner+draft+revision, proves the
        // destination path through Geography Contracts and calls the SAME rate authority once. Registered
        // once, scoped, read-only; it is not a publication pointer and has no live Order/Storefront consumer.
        services.AddScoped<IShippingCapturedRevisionQuoteLookup, ShippingCapturedRevisionQuoteLookup>();
        // TB-270-R1: the additive read seam that exposes the CAPTURED scheduling inputs (exact group/rate
        // row duration, method timing policy, receiving/carrier/processing weeks) WITHOUT destination,
        // measurements, currency, rate selection or any provider/Geography call. Read-only, Contracts-only
        // and deliberately without a caller yet: the later attempt-plan owner is a separate reviewed task.
        services.AddScoped<IShippingAttemptSchedulingLookup, ShippingAttemptSchedulingLookup>();
        // Packaging fee is a Shipping-owned commercial fact kept SEPARATE from the freight charge:
        // this read-only seam answers "what is the packaging component" without ever mutating a quote.
        services.AddScoped<IShippingPackagingFeeLookup, ShippingPackagingFeeLookup>();
        // Forward-looking read-only composition of the two existing components (carrier freight +
        // packaging). It adds no new business rule and has no live Checkout consumer yet.
        services.AddScoped<IShippingShipmentCostLookup, ShippingShipmentCostLookup>();
        // Admin authoring seam for Shipping-owned rate policies and coverage grants. Registered here
        // (module-owned DI) so no Host edit is needed for the data path; the HTTP layer stays in
        // Tooba.Shipping.Endpoints and is wired by the Host at 055.
        services.AddScoped<IShippingRateCoverageDirectory, ShippingRateCoverageDirectory>();
        // TB-161/TB-163 seam: the method-scoped coverage restriction directory is satisfied by the SAME
        // module-owned adapter (it implements both read ports). Without this registration the Shipping
        // command handler cannot be activated and the whole Host fails DI validation.
        services.AddScoped<IShippingMethodCoverageDirectory, ShippingRateCoverageDirectory>();
        // Admin authoring seam for Shipping-owned packaging fee policies, separate from rate policies.
        services.AddScoped<IShippingPackagingPolicyDirectory, ShippingPackagingPolicyDirectory>();
        // Admin authoring seam for the Shipping-owned weekly operating schedule (carrier pickup/dispatch
        // availability). Registered here (module-owned DI) so no Host edit is needed for the data path;
        // the HTTP layer stays in Tooba.Shipping.Endpoints.
        services.AddScoped<IShippingOperatingScheduleDirectory, ShippingOperatingScheduleDirectory>();
        // Read-only operational evaluation seam: composes the EXISTING rate engine, packaging resolver and
        // schedule evaluator into one auditable answer. It adds no new pricing rule, writes nothing and has
        // no live Checkout consumer yet.
        services.AddScoped<IShippingOperationalQuoteLookup, ShippingOperationalQuoteLookup>();
        // Destination identity stays Geography-owned: this adapter validates submitted scope ids through
        // the Geography Contracts read seam only (never a foreign DbContext or cross-schema FK).
        services.AddScoped<IShippingDestinationScopeValidator, GeographyDestinationScopeValidator>();
        // Method identity stays Fulfillment-owned: an option code is never hardcoded here, it is looked up
        // in the real shipping catalog through the Fulfillment Contracts read seam.
        services.AddScoped<IShippingMethodOptionValidator, FulfillmentShippingMethodOptionValidator>();
        // TB-188 authoring context: the admin panel must read the effective edition, configured default
        // currency and ACTIVE content languages from their real owners (platform edition context,
        // StoreContext.Contracts, Localization.Contracts) instead of treating preview fixtures as store
        // configuration. Read-only, Contracts-only, and no cache/fallback of its own.
        services.AddScoped<IShippingAuthoringContextSource, ShippingAuthoringContextSource>();
        // D3 authoring drafts: Shipping-owned draft/group/area persistence and the Geography Contracts
        // ancestry proof for submitted selections. Both are module-owned; the owner scope is mapped to
        // the persisted owner representation only inside the adapter.
        services.AddScoped<IShippingAuthoringDraftDirectory, ShippingAuthoringDraftDirectory>();
        services.AddScoped<IShippingAuthoringDestinationResolver, ShippingAuthoringDestinationResolver>();
        services.AddScoped<IShippingAuthoringDestinationFactsReader, ShippingAuthoringDestinationFactsReader>();
        // TB-197 draft type assignment: the shared type catalog stays Fulfillment-owned and is read ONLY
        // through its Contracts seam (no foreign DbContext, no local taxonomy, no cache). Registered
        // scoped once, like every other module-owned adapter.
        services.AddScoped<IShippingTypeCatalogReader, FulfillmentShippingTypeCatalogReader>();
        // TB-219: ONE versioned selected-capture pointer for an exact owner + canonical service/option. The
        // SAME scoped adapter serves the internal Application write/read port and the Contracts-only selected
        // revision reader, so there is a single selection authority. It stores no payload copy, never takes a
        // snapshot itself and has no public route, HTTP handler or Order consumer yet.
        services.AddScoped<ShippingSelectedCapturedRevisionDirectory>();
        services.AddScoped<IShippingSelectedCapturedRevisionDirectory>(
            provider => provider.GetRequiredService<ShippingSelectedCapturedRevisionDirectory>());
        services.AddScoped<IShippingSelectedCapturedRevisionLookup>(
            provider => provider.GetRequiredService<ShippingSelectedCapturedRevisionDirectory>());
        // TB-296: read-only Offer shipping binding seam. Lists the published, active methods of one trusted
        // owner + real shipping type using the same single selection authority and the immutable draft id as
        // the stable method identity. No publication, no write, no fallback to a draft/current revision.
        services.AddScoped<IOfferShippingMethodLookup, ShippingOfferMethodLookup>();
        services.AddDbContext<ShippingDbContext>((sp, options) =>
        {
            var connection = ToobaNpgsql.ResolveForContext(
                sp.GetRequiredService<ICurrentCommerceContext>(),
                sp.GetRequiredService<IDatabaseConnectionResolver>());
            ToobaNpgsql.ConfigureModuleContext(
                options,
                connection,
                ShippingDbContext.Schema,
                typeof(ShippingDbContext));
        });
    }
}
