using Tooba.Order.Application.Storefront.Services;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Contracts.Storefront;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class StorefrontPromotionAcceptanceHandoffTests
{
    [Fact]
    public void Recovery_requires_original_request_and_selection_not_just_the_stable_cart_key()
    {
        var actor = Guid.NewGuid();
        var cart = Guid.NewGuid();
        var method = Guid.NewGuid();
        var scope = new OrderPromotionIntentScope("deployment", "Marketplace", null, Guid.NewGuid(), "IR");
        var key = StorefrontPromotionAcceptanceHandoff.StableKey(scope, actor, cart);
        var input = new StorefrontPromotionAcceptanceInput("original-proposal", new string('a', 64), method);
        var request = new StorefrontStartPaymentRequest(cart, null, 3, "exact-operation", false, null, actor,
            ExpectedSelectionRevision: "7", PromotionQuoteVersion: 2, PromotionAcceptance: input);
        var choices = new OrderPromotionIntentSelections(new("IRR", method), 7, [], null);
        var reference = StorefrontPromotionAcceptanceHandoff.Reference(key, scope, actor, request, "IRR", 0, choices);
        var binding = new OrderPromotionCheckoutAcceptanceBinding(key, scope, actor, 3, "exact-operation",
            input.ProposalId, new string('b', 64), input.PayableFingerprint, reference, "IRR", 0,
            DateTimeOffset.UnixEpoch.AddDays(1), false, choices);
        Assert.True(StorefrontPromotionAcceptanceHandoff.MatchesOriginalRequest(binding, request, method, 7));
        Assert.True(StorefrontPromotionAcceptanceHandoff.MatchesOriginalRequest(binding,
            request with { PromotionRecoveryOnly = true }, method, 7)); // validity is a lifecycle gate, not a new quote
        Assert.False(StorefrontPromotionAcceptanceHandoff.MatchesOriginalRequest(binding,
            request with { IdempotencyKey = "changed" }, method, 7));
        Assert.False(StorefrontPromotionAcceptanceHandoff.MatchesOriginalRequest(binding,
            request with { PromotionAcceptance = input with { PayableFingerprint = new string('c', 64) } }, method, 7));
        Assert.False(StorefrontPromotionAcceptanceHandoff.MatchesOriginalRequest(binding, request, Guid.NewGuid(), 7));
        Assert.False(StorefrontPromotionAcceptanceHandoff.MatchesOriginalRequest(binding, request, method, 8));
    }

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
