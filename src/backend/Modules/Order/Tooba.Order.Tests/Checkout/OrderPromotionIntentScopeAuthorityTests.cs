using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Checkout.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class OrderPromotionIntentScopeAuthorityTests
{
    [Fact]
    public void Correct_actor_does_not_authorize_another_store_market_or_deployment()
    {
        var storeId = Guid.NewGuid();
        var commerce = new CommerceContext(new(ToobaEdition.Marketplace, "test-deployment"), null,
            new ConnectionReference("test-db"), "test");
        var store = new StoreCommerceContext("IR", "IRR", "Marketplace")
        {
            MerchandisingStoreId = storeId, AllowedMarkets = ["IR"]
        };
        var scope = new OrderPromotionIntentScope("test-deployment", "Marketplace", null, storeId, "IR");
        Assert.True(OrderPromotionIntentScopeAuthority.Matches(scope, commerce, store));
        Assert.False(OrderPromotionIntentScopeAuthority.Matches(scope with { StoreId = Guid.NewGuid() }, commerce, store));
        Assert.False(OrderPromotionIntentScopeAuthority.Matches(scope with { Market = "US" }, commerce, store));
        Assert.False(OrderPromotionIntentScopeAuthority.Matches(scope with { DeploymentId = "other" }, commerce, store));
        Assert.False(OrderPromotionIntentScopeAuthority.Matches(scope with { TenantId = "other" }, commerce, store));
        Assert.False(OrderPromotionIntentScopeAuthority.Matches(scope, commerce, null));
    }
}
