using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Localization;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.ModuleContracts;
using Tooba.Pricing.Application.Ports;
using Tooba.Pricing.Contracts.Errors;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Pricing.Contracts.Seller;
using Tooba.Pricing.Infrastructure.Adapters;
using Tooba.Pricing.Infrastructure.Persistence;
using Tooba.Pricing.Infrastructure.Outbox;
using Tooba.Persistence;

namespace Tooba.Pricing.Infrastructure.DependencyInjection;

/// <summary>
/// ماژول Pricing: حقیقت مبلغ نوشته‌شده برای Offer. Product و Offer مبلغ ندارند؛ مالیات و FX اینجا محاسبه نمی‌شوند.
/// </summary>
public sealed class PricingModule : IToobaModule
{
    /// <inheritdoc />
    public string Name => "Pricing";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        services.AddSingleton<IOutboxModuleRegistration, PricingOutboxRegistration>();
        // Pricing is INTERNAL_ONLY (zero HTTP routes, no Endpoints project): the module-owned error
        // catalog contributor and resource set are registered by the Infrastructure composition root,
        // exactly as the certified Inventory precedent. Both concrete types stay Contracts-owned.
        services.AddSingleton<IErrorCatalogContributor, PricingErrorCatalogContributor>();
        services.AddSingleton<IErrorResourceSet, PricingErrorResourceSet>();
        services.AddScoped<IPricingUseCaseGuard, OpenPricingUseCaseGuard>();
        services.Configure<PricingCurrenciesOptions>(configuration.GetSection(PricingCurrenciesOptions.SectionName));
        services.AddSingleton<ICurrencyReferenceReader, SystemCurrencyReference>();
        services.AddSingleton<IHistoricalCurrencyRateReader, HistoricalCurrencyRateReader>();
        services.AddScoped<IPriceDirectory, PriceDirectory>();
        services.AddScoped<IPricingDevelopmentSeedGateway, PricingDevelopmentSeedGateway>();
        services.AddScoped<IPriceLookupGateway>(sp => (PriceDirectory)sp.GetRequiredService<IPriceDirectory>());
        services.AddScoped<IMerchandisingPriceBatchLookup>(sp => (PriceDirectory)sp.GetRequiredService<IPriceDirectory>());
        services.AddScoped<IBundlePriceDirectory>(sp => (PriceDirectory)sp.GetRequiredService<IPriceDirectory>());
        services.AddScoped<IBundlePriceLookupGateway>(sp => (PriceDirectory)sp.GetRequiredService<IPriceDirectory>());
        services.AddScoped<ISellerOfferPricingGateway>(sp => (PriceDirectory)sp.GetRequiredService<IPriceDirectory>());
        services.AddScoped<IPriceQueryGateway>(sp => (PriceDirectory)sp.GetRequiredService<IPriceDirectory>());
        services.AddScoped<IPriceItemScopeQueryGateway, ItemScopePriceQueryGateway>();
        services.AddScoped<IOfferPriceHistoryReader>(sp => (PriceDirectory)sp.GetRequiredService<IPriceDirectory>());
        services.AddScoped<IPricingSchemaMigrator, PricingSchemaMigrator>();
        services.AddScoped<Tooba.Pricing.Contracts.Ports.IOfferPriceReferenceReader, Tooba.Pricing.Infrastructure.Adapters.OfferPriceReferenceReader>();
        services.AddModuleSchemaMigrator("Pricing", ModuleSchemaMigrationOrder.Pricing, (sp, ct) => sp.GetRequiredService<IPricingSchemaMigrator>().MigrateAsync(ct));
        services.AddDbContext<PricingDbContext>((sp, options) =>
        {
            var connectionString = ToobaNpgsql.ResolveForContext(
                sp.GetRequiredService<ICurrentCommerceContext>(),
                sp.GetRequiredService<IDatabaseConnectionResolver>());
            ToobaNpgsql.ConfigureModuleContext(
                options,
                connectionString,
                PricingDbContext.Schema,
                typeof(PricingDbContext));
            // Admit every new Offer reference through its owning authority before local persistence.
            // Resolve lazily: configuring this module's DbContext must not open a foreign context.
            options.AddInterceptors(new DurableReferenceAdmissionInterceptor(
                (id, ct) => sp.GetRequiredService<Tooba.Offer.Contracts.Ports.IOfferReferenceProtection>().ProtectAsync(id, ct),
                () => new SemanticException(new SemanticError(Tooba.Pricing.Contracts.Errors.PricingErrorCodes.OfferMissing)),
                new ReferenceAdmissionField(typeof(Tooba.Pricing.Domain.Aggregates.AuthoredPrice), nameof(Tooba.Pricing.Domain.Aggregates.AuthoredPrice.OfferId)),
                new ReferenceAdmissionField(typeof(Tooba.Pricing.Domain.Aggregates.PriceChangeFact), nameof(Tooba.Pricing.Domain.Aggregates.PriceChangeFact.OfferId))));
            options.AddInterceptors(sp.GetRequiredService<OutboxSaveChangesInterceptor>());
        });
    }
}
