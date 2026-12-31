using System.Text.Json;
using Tooba.Promotion.Contracts.Checkout.V2;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionClaimReversalsContractTests
{
    [Fact]
    public void Partial_occurrence_roundtrip_keeps_original_share_and_separate_payment_evidence()
    {
        // Contract fixture only, never an owner approval, refund, claim or payout.
        var claim = Guid.NewGuid();
        var checkout = Guid.NewGuid();
        var revision = Guid.NewGuid();
        var campaign = Guid.NewGuid();
        var consumed = Guid.NewGuid();
        var sellerOrder = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var benefit = Guid.NewGuid();
        var plan = Guid.NewGuid();
        var allocation = Guid.NewGuid();
        var hash = new string('a', 64);
        var orderHash = new string('b', 64);
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var lookup = new PromotionClaimReversalLookup(checkout, claim, Guid.NewGuid(), Guid.NewGuid(), consumed,
            hash, hash, orderHash, PromotionClaimReversalSource.Return, Guid.NewGuid(), Guid.NewGuid());
        var originalReceipt = new PromotionClaimReceipt(consumed, claim,
            new(claim, checkout, PromotionClaimStatus.Consumed, 2, now.AddDays(1)), Guid.NewGuid());
        var payment = new PromotionClaimReversalPaymentEvidence(PromotionClaimReversalPaymentKind.VerifiedRefund,
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "fixture-h4-receipt", hash, 899);
        var route = new PromotionClaimReversalRoute(revision, plan, allocation,
            PromotionClaimAllocationDimension.Merchandise, "platform", null, seller, "original-route", "3",
            now, now.AddDays(1));
        var portion = new PromotionClaimAwardPortionReversal(0, 0, Guid.NewGuid(), benefit, sellerOrder, seller,
            PromotionClaimAllocationDimension.Merchandise, Guid.NewGuid(), null, null, null,
            2, 50, 50, 101, hash);
        var share = new PromotionClaimFundingShareReversal(0, 1, plan, allocation, sellerOrder, seller,
            "platform", null, 101, hash, route);
        var instruction = new PromotionClaimReversalInstruction(1, lookup, campaign, revision, hash,
            hash, "fixture-owner", "fixture-source-policy", "1", PromotionClaimReversalExtent.Partial,
            "IRR", 0, payment, [portion], [share]);
        var receipt = new PromotionClaimReversalReceipt(1, lookup, instruction.SourceInstructionFingerprint,
            PromotionClaimReversalState.Applied, campaign, revision, hash, originalReceipt, "IRR", 0, payment,
            "fixture-promotion-policy", "4", hash, Guid.NewGuid(), hash, now, [portion], [share]);

        var copy = JsonSerializer.Deserialize<PromotionClaimReversalInstruction>(JsonSerializer.Serialize(instruction))!;
        var recovered = JsonSerializer.Deserialize<PromotionClaimReversalReceipt>(JsonSerializer.Serialize(receipt))!;

        Assert.Equal(PromotionClaimReversalExtent.Partial, copy.Extent);
        Assert.Equal(lookup, recovered.Lookup);
        Assert.Equal(instruction.SourceInstructionFingerprint, recovered.SourceInstructionFingerprint);
        Assert.Equal(originalReceipt, recovered.OriginalConsumedReceipt);
        Assert.Equal(PromotionClaimStatus.Consumed, recovered.OriginalConsumedReceipt!.Claim!.Status);
        Assert.Equal(payment, recovered.PaymentEvidence);
        Assert.Equal(portion, Assert.Single(recovered.AwardPortions));
        Assert.Equal(share, Assert.Single(recovered.FundingShares));
        Assert.Equal(899L, recovered.PaymentEvidence!.RefundMinor);
        Assert.Equal(101L, Assert.Single(recovered.FundingShares).ReversalMinor);
        Assert.NotEqual(lookup.OperationId, payment.RefundOperationId!.Value);
        Assert.Null(Assert.Single(recovered.FundingShares).ProviderPartyId);
    }

    [Fact]
    public void Defaults_are_not_an_approved_owner_occurrence_or_payment_outcome()
    {
        Assert.Equal(PromotionClaimReversalSource.Unknown, default(PromotionClaimReversalSource));
        Assert.Equal(PromotionClaimReversalExtent.Unknown, default(PromotionClaimReversalExtent));
        Assert.Equal(PromotionClaimReversalPaymentKind.Unknown, default(PromotionClaimReversalPaymentKind));
        Assert.Equal(PromotionClaimReversalState.Unknown, default(PromotionClaimReversalState));
        Assert.NotEqual(PromotionClaimReversalPaymentKind.ApprovedNoBuyerRefund,
            default(PromotionClaimReversalPaymentKind));
        Assert.NotEqual(PromotionClaimReversalState.Applied, default(PromotionClaimReversalState));
    }
}
