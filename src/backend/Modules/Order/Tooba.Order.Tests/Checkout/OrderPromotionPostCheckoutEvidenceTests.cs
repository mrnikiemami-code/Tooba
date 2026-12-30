using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Checkout.Persistence;
using Tooba.Promotion.Contracts.Checkout.V2;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class OrderPromotionPostCheckoutEvidenceTests
{
    [Fact]
    public void Whole_checkout_seller_set_is_order_independent_bounded_and_unique()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var hash = OrderPromotionPostCheckoutEvidence.SellerFingerprint([a, b]);
        Assert.NotNull(hash);
        Assert.Equal(hash, OrderPromotionPostCheckoutEvidence.SellerFingerprint([b, a]));
        Assert.NotEqual(hash, OrderPromotionPostCheckoutEvidence.SellerFingerprint([a]));
        Assert.Null(OrderPromotionPostCheckoutEvidence.SellerFingerprint([a, a]));
        Assert.Null(OrderPromotionPostCheckoutEvidence.SellerFingerprint([Guid.Empty]));
        Assert.Null(OrderPromotionPostCheckoutEvidence.SellerFingerprint([]));
    }

    [Theory]
    [InlineData(OrderPromotionTerminalOperation.Commit, OrderPromotionTerminalReason.Unspecified, PromotionClaimStatus.Consumed)]
    [InlineData(OrderPromotionTerminalOperation.Release, OrderPromotionTerminalReason.CheckoutCancelled, PromotionClaimStatus.Released)]
    public void Only_exact_success_receipt_finishes_the_durable_decision(OrderPromotionTerminalOperation operation,
        OrderPromotionTerminalReason reason, PromotionClaimStatus status)
    {
        var key = new OrderPromotionReserveLookup(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var scope = new OrderPromotionIntentScope("test", "Marketplace", null, Guid.NewGuid(), "IR");
        var fact = new OrderPromotionPostCheckoutFact(key, scope, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), now, now.AddMinutes(5), new(operation, reason, "accepted", new string('A', 64)));
        var receipt = new PromotionClaimReceipt(fact.OperationId, key.ClaimId,
            new(key.ClaimId, key.CheckoutId, status, 2, fact.ClaimExpiresAt), Guid.NewGuid());
        Assert.NotNull(OrderPromotionPostCheckoutDispatcher.Project(fact, receipt));
        Assert.Null(OrderPromotionPostCheckoutDispatcher.Project(fact, receipt with { OperationId = Guid.NewGuid() }));
        Assert.Null(OrderPromotionPostCheckoutDispatcher.Project(fact, receipt with { EventId = Guid.Empty }));
        Assert.Null(OrderPromotionPostCheckoutDispatcher.Project(fact, receipt with { Claim = receipt.Claim! with { Status = PromotionClaimStatus.Expired } }));
        Assert.Null(OrderPromotionPostCheckoutDispatcher.Project(fact, receipt with { Claim = receipt.Claim! with { Version = 1 } }));
        Assert.Null(OrderPromotionPostCheckoutDispatcher.Project(fact, receipt with { RejectionCode = "stale" }));
    }
}
