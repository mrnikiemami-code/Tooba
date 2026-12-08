using Tooba.Catalog.Infrastructure;
using Tooba.Identity.Infrastructure;
using Tooba.ModuleContracts;
using Tooba.Offer.Infrastructure;
using Tooba.Offer.Infrastructure.DependencyInjection;
using Tooba.Party.Infrastructure;
using Tooba.Pricing.Infrastructure.DependencyInjection;
using Tooba.Inventory.Infrastructure.DependencyInjection;
using Tooba.Cart.Infrastructure.DependencyInjection;
using Tooba.Order.Infrastructure;
using Tooba.Tax.Infrastructure.DependencyInjection;
using Tooba.Promotion.Infrastructure.DependencyInjection;
using Tooba.Payment.Infrastructure.Adapters;
using Tooba.Payment.Infrastructure.DependencyInjection;
using Tooba.Payment.Infrastructure.Directories;
using Tooba.Payment.Infrastructure.Messaging;
using Tooba.Payment.Infrastructure.Providers;
using Tooba.Reviews.Infrastructure;
using Tooba.ProductQnA.Infrastructure;
using Tooba.BulkInquiry.Infrastructure;
using Tooba.Wishlist.Infrastructure;
using Tooba.AddressBook.Infrastructure.DependencyInjection;
using Tooba.CustomerProfile.Infrastructure.DependencyInjection;
using Tooba.CustomerAudience.Infrastructure.DependencyInjection;
using Tooba.Localization.Infrastructure;
using Tooba.UserPreference.Infrastructure;
using Tooba.OperatorProfile.Infrastructure;
using Tooba.Content.Infrastructure;
using Tooba.Media.Infrastructure;
using Tooba.PageComposition.Infrastructure;
using Tooba.ProductWorkspace.Infrastructure;
using Tooba.Story.Infrastructure.DependencyInjection;
using Tooba.Story.Infrastructure.Development;
using Tooba.Fulfillment.Infrastructure.DependencyInjection;
using Tooba.Returns.Infrastructure.DependencyInjection;
using Tooba.Settlement.Infrastructure.DependencyInjection;
using Tooba.Notification.Infrastructure.DependencyInjection;
using Tooba.AccessControl.Infrastructure;
using Tooba.Support.Infrastructure.DependencyInjection;
using Tooba.Wallet.Infrastructure.Adapters;
using Tooba.Wallet.Infrastructure.DependencyInjection;
using Tooba.Wallet.Infrastructure.Persistence;
using Tooba.StoreContext.Infrastructure.DependencyInjection;
using Tooba.Geography.Infrastructure.DependencyInjection;
using Tooba.Shipping.Infrastructure.DependencyInjection;

namespace Tooba.Host.Composition;

/// <summary>
/// ریشهٔ ترکیب صریح ماژول‌ها. فهرست دستی است تا استخراج بعدی سرویس بدون وابستگی مصرف‌کننده به جزئیات in-process بماند.
/// منطق کسب‌وکار اینجا نوشته نمی‌شود.
/// </summary>
internal static class ToobaModuleComposition
{
    /// <summary>
    /// ماژول‌های ثبت‌شده در این استقرار. کشف اسمبلی انجام نمی‌شود.
    /// </summary>
    public static IReadOnlyList<IToobaModule> Modules { get; } =
    [
        new StoreContextModule(),
        new IdentityModule(),
        new PartyModule(),
        new CatalogModule(),
        new OfferModule(),
        new PricingModule(),
        new InventoryModule(),
        new CartModule(),
        new OrderModule(),
        new TaxModule(),
        new PromotionModule(),
        new ReviewsModule(),
        new ProductQnAModule(),
        new BulkInquiryModule(),
        new WishlistModule(),
        new AddressBookModule(),
        new CustomerProfileModule(),
        new CustomerAudienceModule(),
        new UserPreferenceModule(),
        new LocalizationModule(),
        new OperatorProfileModule(),
        new ContentModule(),
        new MediaModule(),
        new PageCompositionModule(),
        new ProductWorkspaceModule(),
        new StoryModule(),
        new PaymentModule(),
        new FulfillmentModule(),
        new ReturnsModule(),
        new SettlementModule(),
        new SupportModule(),
        new WalletModule(),
        new NotificationModule(),
        new AccessControlModule(),
        new GeographyModule(),
        // Shipping is composed so its ShippingDbContext and existing IShippingRateQuoteLookup seam are
        // resolvable, exactly once and scoped. Like Geography, ShippingModule deliberately registers NO
        // IModuleSchemaMigrator: the running Development Host auto-applies every registered migrator at
        // startup, so registering one here would emit shipping DDL implicitly. See
        // SHIPPING-MVP-ACTIVATION-053 for the activation boundary.
        new ShippingModule(),
    ];

    /// <summary>
    /// هر ماژول را به ترتیب فهرست صریح ثبت می‌کند. Host فقط ترکیب می‌کند.
    /// </summary>
    public static IServiceCollection AddToobaModules(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        foreach (var module in Modules)
        {
            module.AddServices(services, configuration, environment);
        }

        return services;
    }
}

// No registration in the product container, no configuration flag or HTTP switch.
// Only a private in-process TestServer can supply this internal composition seam.
internal interface IPrivateHostTestRoutes
{
    void Map(IEndpointRouteBuilder endpoints);
}

internal static class PrivateHostTestRoutes
{
    internal static void MapIfRegistered(WebApplication app)
    {
        if (app.Services.GetService<IPrivateHostTestRoutes>() is not { } routes) return;
        var server = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>().GetType();
        if (!app.Environment.IsDevelopment()
            || server.FullName != "Microsoft.AspNetCore.TestHost.TestServer"
            || server.Assembly.GetName().Name != "Microsoft.AspNetCore.TestHost")
            throw new InvalidOperationException("Private test endpoints require an in-process Development TestServer.");
        routes.Map(app);
    }
}
