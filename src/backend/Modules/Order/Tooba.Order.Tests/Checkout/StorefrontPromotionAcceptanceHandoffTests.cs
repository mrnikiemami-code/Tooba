using Tooba.Order.Application.Storefront.Services;
using Tooba.Order.Contracts.Storefront;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class StorefrontPromotionAcceptanceHandoffTests
{
    [Fact]
    public void Exact_cart_operation_is_stable_across_quote_changes_and_separated_by_owner()
    {
        var actor = Guid.NewGuid();
        var cart = Guid.NewGuid();
        var scope = new OrderPromotionIntentScope("deployment", "Marketplace", null, Guid.NewGuid(), "IR");
        var key = StorefrontPromotionAcceptanceHandoff.StableKey(scope, actor, cart);
        Assert.Equal(key, StorefrontPromotionAcceptanceHandoff.StableKey(scope, actor, cart));
        // A market or price change is acceptance material, not permission to mint another operation.
        Assert.Equal(key, StorefrontPromotionAcceptanceHandoff.StableKey(scope with { Market = "other" }, actor, cart));
        Assert.NotEqual(key, StorefrontPromotionAcceptanceHandoff.StableKey(scope, Guid.NewGuid(), cart));
        Assert.NotEqual(key, StorefrontPromotionAcceptanceHandoff.StableKey(scope with { StoreId = Guid.NewGuid() }, actor, cart));
        Assert.NotEqual(key, StorefrontPromotionAcceptanceHandoff.StableKey(scope, actor, Guid.NewGuid()));
        Assert.Equal(4, new[] { key.OperationId, key.IntentId, key.ClaimId, key.CheckoutId }.Distinct().Count());
        Assert.All(new[] { key.OperationId, key.IntentId, key.ClaimId, key.CheckoutId }, id => Assert.NotEqual(Guid.Empty, id));
    }
}
