using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tooba.BuildingBlocks;
using Tooba.ModuleContracts;
using Tooba.Cart.Contracts;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Cart.Application;
using Tooba.Cart.Application.Conversion;
using Tooba.Cart.Application.Lifetime;
using Tooba.Cart.Application.Ports;
using Tooba.Cart.Application.Presentation;
using Tooba.Cart.Infrastructure.Lifetime;
using Tooba.Cart.Infrastructure.Persistence;
using Tooba.Persistence;

namespace Tooba.Cart.Infrastructure.DependencyInjection;

/// <summary>
/// ماژول Cart: سبد Offerمحور. سفارش، پرداخت، موجودی و منبع حقیقت قیمت اینجا نیستند.
/// عمر/انقضای سبد، سیاست ماندگاری و کارگر پس‌زمینه مالکیت Cart است، نه Host.
/// </summary>
public sealed class CartModule : IToobaModule
{
    /// <inheritdoc />
    public string Name => "Cart";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        services.Configure<CartLifetimeOptions>(configuration.GetSection(CartLifetimeOptions.SectionName));
        services.Configure<CartExpiryOptions>(configuration.GetSection(CartExpiryOptions.SectionName));
        services.AddSingleton<IOutboxModuleRegistration, CartOutboxRegistration>();
        services.AddScoped<ICartUseCaseGuard, OpenCartUseCaseGuard>();
        services.AddScoped<ICartDirectory, CartDirectory>();
        services.AddScoped<ICartOfferUsageReader, Tooba.Cart.Infrastructure.Directories.CartOfferUsageReader>();
        services.AddScoped<ICartConversionPort, CartConversionAdapter>();
        services.AddScoped<ICartQueryGateway>(sp => (CartDirectory)sp.GetRequiredService<ICartDirectory>());
        services.AddScoped<ICartAuthenticatedAccessReader, Tooba.Cart.Infrastructure.Directories.CartAuthenticatedAccessReader>();
        services.AddScoped<ICartEligibilitySnapshotReader, Tooba.Cart.Infrastructure.Directories.CartEligibilitySnapshotReader>();
        services.AddScoped<ICartExpiryReconciler, CartExpiryReconciler>();
        services.AddScoped<ICartPersistenceHoursResolver, CatalogCartPersistenceHoursResolver>();
        services.AddScoped<CartPersistenceHoursSource>();
        services.AddScoped<ICartPersistenceHoursSource>(sp => sp.GetRequiredService<CartPersistenceHoursSource>());
        services.AddScoped<Tooba.Cart.Contracts.Lifetime.ICartPersistenceHoursSource>(
            sp => sp.GetRequiredService<CartPersistenceHoursSource>());
        services.AddScoped<ICartCommerceContextResolver, CartCommerceContextResolver>();
        services.AddScoped<CartPresentationComposer>();
        services.AddScoped<Tooba.Cart.Contracts.ICartPresentationGateway>(sp => sp.GetRequiredService<CartPresentationComposer>());
        services.AddHostedService<CartExpiryWorker>();
        services.AddModuleSchemaMigrator<CartDbContext>("Cart", ModuleSchemaMigrationOrder.Cart);
        services.AddDbContext<CartDbContext>((sp, options) =>
        {
            var connectionString = ToobaNpgsql.ResolveForContext(
                sp.GetRequiredService<ICurrentCommerceContext>(),
                sp.GetRequiredService<IDatabaseConnectionResolver>());
            ToobaNpgsql.ConfigureModuleContext(
                options,
                connectionString,
                CartDbContext.Schema,
                typeof(CartDbContext));
            // Admit every new Offer reference through its owning authority before local persistence.
            // Resolve lazily: configuring this module's DbContext must not open a foreign context.
            options.AddInterceptors(new DurableReferenceAdmissionInterceptor(
                (id, ct) => sp.GetRequiredService<Tooba.Offer.Contracts.Ports.IOfferReferenceProtection>().ProtectAsync(id, ct),
                () => new SemanticException(new SemanticError(Tooba.Cart.Contracts.Errors.CartErrorCodes.OfferUnavailable)),
                new ReferenceAdmissionField(typeof(Tooba.Cart.Domain.Entities.CartLine), nameof(Tooba.Cart.Domain.Entities.CartLine.OfferId))));
            options.AddInterceptors(sp.GetRequiredService<OutboxSaveChangesInterceptor>());
        });
    }
}
