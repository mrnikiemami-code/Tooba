using Tooba.Inventory.Infrastructure.Messaging;
using Tooba.Inventory.Infrastructure.Adapters;
using Tooba.Inventory.Infrastructure.Directories;
using Tooba.Inventory.Contracts.Seller;
using Tooba.Inventory.Contracts.Orders;
using Tooba.Inventory.Contracts.Checkout;
using Tooba.Inventory.Contracts.Availability;
using Tooba.Inventory.Contracts.Returns;
using Tooba.Inventory.Contracts.Fulfillment;
using Tooba.Inventory.Contracts.Cart;
using Tooba.Inventory.Application.Orders;
using Tooba.Inventory.Application.Checkout;
using Tooba.Inventory.Application.Ports;
﻿using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Localization;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.ModuleContracts;
using Tooba.Inventory.Contracts.Errors;
using Tooba.Inventory.Infrastructure.Persistence;
using Tooba.Persistence;

namespace Tooba.Inventory.Infrastructure.DependencyInjection;

/// <summary>
/// ماژول Inventory: حقیقت موجودی Offer در محل. Product و Offer ستون موجودی ندارند؛ Cart اینجا نیست.
/// </summary>
public sealed class InventoryModule : IToobaModule
{
    /// <inheritdoc />
    public string Name => "Inventory";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        services.AddSingleton<IOutboxModuleRegistration, InventoryOutboxRegistration>();
        services.AddSingleton<IErrorCatalogContributor, InventoryErrorCatalogContributor>();
        services.AddSingleton<IErrorResourceSet, InventoryErrorResourceSet>();
        services.AddScoped<IInventoryUseCaseGuard, OpenInventoryUseCaseGuard>();
        services.AddScoped<IInventoryDirectory, InventoryDirectory>();
        services.AddScoped<IInventoryReturnGateway, InventoryReturnGateway>();
        // TB-265: quantity-safe release of the unconsumed hold behind a closed courier-return obligation.
        services.AddScoped<Tooba.Inventory.Contracts.Returns.IInventoryReturnObligationRelease, InventoryReturnObligationRelease>();
        services.AddScoped<IInventoryAvailabilityGateway>(sp => (InventoryDirectory)sp.GetRequiredService<IInventoryDirectory>());
        services.AddScoped<ISellerOfferInventoryGateway>(sp => (InventoryDirectory)sp.GetRequiredService<IInventoryDirectory>());
        services.AddScoped<IInventoryProvisioningGateway, InventoryProvisioningDirectory>();
        services.AddScoped<IOfferFulfillmentChangeGate, OfferFulfillmentChangeGate>();
        services.AddScoped<ISellerOfferAllocationGateway>(sp => (InventoryDirectory)sp.GetRequiredService<IInventoryDirectory>());
        services.AddScoped<IOfferInventoryHistoryReader>(sp => (InventoryDirectory)sp.GetRequiredService<IInventoryDirectory>());
        services.AddScoped<IFulfillmentInventoryLifecyclePort>(sp => (InventoryDirectory)sp.GetRequiredService<IInventoryDirectory>());
        services.AddScoped<ICartInventoryHoldPort>(sp => (InventoryDirectory)sp.GetRequiredService<IInventoryDirectory>());
        services.AddScoped<IInventoryPaymentHoldGate>(sp => (InventoryDirectory)sp.GetRequiredService<IInventoryDirectory>());
        services.AddScoped<IInventoryPaymentHoldExtensionPort>(sp => (InventoryDirectory)sp.GetRequiredService<IInventoryDirectory>());
        services.AddScoped<Tooba.Inventory.Contracts.Replacement.IDamagedReplacementInventoryPort>(
            sp => (InventoryDirectory)sp.GetRequiredService<IInventoryDirectory>());
        services.AddScoped<IInventoryQueryGateway, Adapters.InventoryQueryGateway>();
        services.AddScoped<IInventoryDevelopmentSeedGateway, Adapters.InventoryDevelopmentSeedGateway>();
        services.AddScoped<IInventorySchemaMigrator, Adapters.InventorySchemaMigrator>();
        services.AddScoped<ICheckoutInventoryReservationPort, CheckoutInventoryReservationAdapter>();
        services.AddScoped<IOrderInventoryLifecyclePort, OrderInventoryLifecycleAdapter>();
        services.AddScoped<Tooba.Inventory.Contracts.Availability.IOfferInventoryReferenceReader, Directories.OfferInventoryReferenceReader>();
        services.AddModuleSchemaMigrator("Inventory", ModuleSchemaMigrationOrder.Inventory, (sp, ct) => sp.GetRequiredService<IInventorySchemaMigrator>().MigrateAsync(ct));
        services.AddDbContext<InventoryDbContext>((sp, options) =>
        {
            var connectionString = ToobaNpgsql.ResolveForContext(
                sp.GetRequiredService<ICurrentCommerceContext>(),
                sp.GetRequiredService<IDatabaseConnectionResolver>());
            ToobaNpgsql.ConfigureModuleContext(
                options,
                connectionString,
                InventoryDbContext.Schema,
                typeof(InventoryDbContext));
            // Admit every new Offer reference through its owning authority before local persistence.
            // Resolve lazily: configuring this module's DbContext must not open a foreign context.
            options.AddInterceptors(new DurableReferenceAdmissionInterceptor(
                (id, ct) => sp.GetRequiredService<Tooba.Offer.Contracts.Ports.IOfferReferenceProtection>().ProtectAsync(id, ct),
                () => new SemanticException(new SemanticError(Tooba.Inventory.Contracts.Errors.InventoryErrorCodes.PositionIdUnknown)),
                new ReferenceAdmissionField(typeof(Tooba.Inventory.Domain.Aggregates.StockPosition), nameof(Tooba.Inventory.Domain.Aggregates.StockPosition.OfferId)),
                new ReferenceAdmissionField(typeof(Tooba.Inventory.Domain.Aggregates.OfferAllocation), nameof(Tooba.Inventory.Domain.Aggregates.OfferAllocation.OfferId)),
                new ReferenceAdmissionField(typeof(Tooba.Inventory.Domain.Aggregates.InventoryChangeFact), nameof(Tooba.Inventory.Domain.Aggregates.InventoryChangeFact.OfferId))));
            options.AddInterceptors(sp.GetRequiredService<OutboxSaveChangesInterceptor>());
        });
    }
}
