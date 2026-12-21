using Tooba.Offer.Contracts.ReturnPolicy;
using Tooba.Offer.Infrastructure.Adapters.Tracing;
using Tooba.Offer.Infrastructure.Outbox;
using Tooba.Offer.Infrastructure.Adapters;
using Tooba.Offer.Contracts.Ports;
using Tooba.Offer.Application.Offers.Ports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tooba.BuildingBlocks;
using Tooba.ModuleContracts;
using Tooba.Offer.Infrastructure.Persistence;
using Tooba.Offer.Application.Offers.ReadModels;
using Tooba.Offer.Application.Offers.Policies;
using Tooba.Persistence;

namespace Tooba.Offer.Infrastructure.DependencyInjection;

/// <summary>
/// Registers the Offer module, which owns seller listings but not price, inventory, or Catalog persistence.
/// </summary>
public sealed class OfferModule : IToobaModule
{
    /// <inheritdoc />
    public string Name => "Offer";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        services.AddSingleton<IOutboxModuleRegistration, OfferOutboxRegistration>();
        services.AddSingleton<IReturnPolicyResolver>(_ =>
        {
            var section = configuration.GetSection(ReturnPolicyOptions.SectionName);
            static int ReadInt(IConfigurationSection s, string key, int fallback) =>
                int.TryParse(s[key], out var v) ? v : fallback;
            static bool ReadBool(IConfigurationSection s, string key, bool fallback) =>
                bool.TryParse(s[key], out var v) ? v : fallback;
            var opts = new ReturnPolicyOptions
            {
                DefaultReturnWindowDays = ReadInt(section, "DefaultReturnWindowDays", 7),
                SellerCanOverrideReturnPolicy = ReadBool(section, "SellerCanOverrideReturnPolicy", true),
                MinReturnWindowDays = ReadInt(section, "MinReturnWindowDays", 1),
                MaxReturnWindowDays = ReadInt(section, "MaxReturnWindowDays", 30),
                AllowNonReturnableOffers = ReadBool(section, "AllowNonReturnableOffers", true),
            };
            return new ReturnPolicyResolver(opts);
        });
        services.AddScoped<IOfferStore, OfferStore>();
        services.AddScoped<OfferDeletionStore>();
        services.AddScoped<IOfferDeletionStore>(sp => sp.GetRequiredService<OfferDeletionStore>());
        services.AddScoped<IOfferReferenceProtection>(sp => sp.GetRequiredService<OfferDeletionStore>());
        services.AddScoped<OfferHistoryStore>();
        services.AddScoped<IOfferHistoryWriter>(sp => sp.GetRequiredService<OfferHistoryStore>());
        services.AddScoped<IOfferHistoryReader>(sp => sp.GetRequiredService<OfferHistoryStore>());
        services.AddSingleton<IPrimaryOfferSelectionPolicy, PrimaryOfferSelectionPolicy>();
        services.AddScoped<OfferReadModelComposer>();
        services.AddScoped<IOfferSellerProductIdLookup, OfferSellerProductIdLookup>();
        services.AddScoped<IOfferLookupGateway>(sp => (OfferStore)sp.GetRequiredService<IOfferStore>());
        services.AddScoped<IOfferGiftEligibilityLookup, Tooba.Offer.Infrastructure.Adapters.OfferGiftEligibilityLookup>();
        services.AddScoped<IOfferQueryGateway>(sp => (OfferStore)sp.GetRequiredService<IOfferStore>());
        services.AddScoped<IOfferItemScopeQueryGateway>(sp => (OfferStore)sp.GetRequiredService<IOfferStore>());
        services.AddScoped<IOfferListQueryPort>(sp => (OfferStore)sp.GetRequiredService<IOfferStore>());
        // TB-228: the same scoped adapter serves the batch fulfillment-assignment read for the storefront
        // projection; a distinct Offer row read, never a cross-module join.
        services.AddScoped<Tooba.Offer.Contracts.Ports.IOfferFulfillmentAssignmentLookup>(
            sp => (OfferStore)sp.GetRequiredService<IOfferStore>());
        services.AddScoped<Tooba.Offer.Application.Offers.Ports.IOfferShippingMethodStore>(
            sp => (OfferStore)sp.GetRequiredService<IOfferStore>());
        services.AddScoped<IOfferSchemaMigrator, OfferSchemaMigrator>();
        services.AddScoped<IOfferDevelopmentSeedGateway, OfferDevelopmentSeedGateway>();
        services.AddModuleSchemaMigrator("Offer", ModuleSchemaMigrationOrder.Offer, (sp, ct) => sp.GetRequiredService<IOfferSchemaMigrator>().MigrateAsync(ct));
        services.AddDbContext<OfferDbContext>((sp, options) =>
        {
            var connectionString = ToobaNpgsql.ResolveForContext(
                sp.GetRequiredService<ICurrentCommerceContext>(),
                sp.GetRequiredService<IDatabaseConnectionResolver>());
            ToobaNpgsql.ConfigureModuleContext(
                options,
                connectionString,
                OfferDbContext.Schema,
                typeof(OfferDbContext));
            options.AddInterceptors(sp.GetRequiredService<OutboxSaveChangesInterceptor>());
        });
    }
}



