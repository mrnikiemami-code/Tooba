using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Checkout.Persistence;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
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

    [Fact]
    public void Late_commit_expired_rejection_requires_immutable_compensation_and_never_confirms_order()
    {
        var key = new OrderPromotionReserveLookup(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var fact = new OrderPromotionPostCheckoutFact(key, new("test", "Marketplace", null, Guid.NewGuid(), "IR"),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), now, now.AddMinutes(1),
            new(OrderPromotionTerminalOperation.Commit, OrderPromotionTerminalReason.Unspecified, "accepted", new string('A', 64)));
        var expired = new PromotionClaimReceipt(fact.OperationId, key.ClaimId,
            new(key.ClaimId, key.CheckoutId, PromotionClaimStatus.Expired, 2, fact.ClaimExpiresAt), Guid.NewGuid(),
            PromotionErrorCodes.CheckoutV2Stale);
        Assert.Null(OrderPromotionPostCheckoutDispatcher.Project(fact, expired));
        var proof = new OrderPromotionPostCheckoutCompensationProof(Guid.NewGuid(), fact.OperationId, fact.EventId,
            fact.Material.AcceptedFingerprint, fact.Material.SellerSetFingerprint, "TEST-compensation-proof", "TEST-no-finality-proof");
        var binding = Assert.IsType<string>(OrderPromotionPostCheckoutEvidence.BindCompensation(fact, proof));
        Assert.Null(OrderPromotionPostCheckoutEvidence.BindCompensation(fact, proof with { OriginalOperationId = Guid.NewGuid() }));
        Assert.Null(OrderPromotionPostCheckoutEvidence.BindCompensation(fact, proof with { SellerSetFingerprint = new string('B', 64) }));
        Assert.Null(OrderPromotionPostCheckoutEvidence.BindCompensation(fact, proof with { NoFinalityReference = "" }));
        Assert.Null(OrderPromotionPostCheckoutEvidence.BindCompensation(fact, proof with { CompensationEventId = fact.EventId }));
        Assert.NotEqual(binding, OrderPromotionPostCheckoutEvidence.BindCompensation(fact, proof with { NoFinalityReference = "TEST-other" }));
        var compensated = fact with { Compensation = new(proof.CompensationEventId, fact.ClaimExpiresAt, binding) };
        Assert.True(OrderPromotionPostCheckoutEvidence.ValidCompensation(fact, compensated.Compensation!));
        foreach (var invalid in new[]
        {
            compensated.Compensation! with { EventId = fact.OperationId },
            compensated.Compensation! with { EventId = fact.Key.OperationId },
            compensated.Compensation! with { At = fact.ClaimExpiresAt.AddTicks(-1) },
            compensated.Compensation! with { OwnerProofReference = "unbound-owner-reference" },
            compensated.Compensation! with { OwnerProofReference = binding.ToLowerInvariant() },
            compensated.Compensation! with { OwnerProofReference = binding[..^1] },
            compensated.Compensation! with { OwnerProofReference = binding[..^1] + "G" }
        })
        {
            Assert.False(OrderPromotionPostCheckoutEvidence.ValidCompensation(fact, invalid));
            Assert.Null(OrderPromotionPostCheckoutDispatcher.Project(fact with { Compensation = invalid }, expired));
        }

        var exact = Assert.IsType<OrderPromotionPostCheckoutReceipt>(OrderPromotionPostCheckoutDispatcher.Project(compensated, expired));
        Assert.False((compensated with { Receipt = exact }).CanConfirmOrder);
        Assert.Null(OrderPromotionPostCheckoutDispatcher.Project(compensated, expired with { RejectionCode = null }));
        var consumed = expired with { Claim = expired.Claim! with { Status = PromotionClaimStatus.Consumed }, RejectionCode = null };
        var originalSuccess = Assert.IsType<OrderPromotionPostCheckoutReceipt>(OrderPromotionPostCheckoutDispatcher.Project(fact, consumed));
        Assert.True((fact with { Receipt = originalSuccess }).CanConfirmOrder);
        Assert.False((fact with { Receipt = originalSuccess with { OperationId = Guid.NewGuid() } }).CanConfirmOrder);
        Assert.False((compensated with { Receipt = originalSuccess }).CanConfirmOrder);
    }
}
