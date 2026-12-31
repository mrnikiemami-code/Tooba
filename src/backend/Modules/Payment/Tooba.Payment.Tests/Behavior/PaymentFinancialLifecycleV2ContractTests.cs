using System.Text.Json;
using Tooba.Payment.Contracts.FinancialLifecycle;
using Xunit;

namespace Tooba.Payment.Tests.Behavior;

public sealed class PaymentFinancialLifecycleV2ContractTests
{
    [Fact]
    public void H4_roundtrip_keeps_pending_refund_ceiling_and_original_occurrence()
    {
        // Contract fixture only, not a proof of a payment, actual refund or approval.
        var checkoutId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        var sellerId = Guid.NewGuid();
        var allocationId = Guid.NewGuid();
        var hash = new string('a', 64);
        var paid = new PaymentV2FinancialSnapshot(1, checkoutId, Guid.NewGuid(), paymentId, Guid.NewGuid(), Guid.NewGuid(), hash,
            "IRR", 0, PaymentV2FinancialState.VerifiedPaid, "capture-receipt", hash,
            [new(sellerId, 1000, 1000,
                [new(allocationId, Guid.NewGuid(), null, null, null, 1000, 1000, new(200, 300, 500))])], null);
        var lookup = new PaymentV2RefundLookup(checkoutId, paymentId, PaymentV2RefundSource.Return,
            Guid.NewGuid(), Guid.NewGuid(), hash);
        var receipt = new PaymentV2RefundReceipt(1, lookup, hash, "IRR", 0, Guid.NewGuid(),
            PaymentV2RefundState.Indeterminate, 300, [new(allocationId, sellerId, 300)], null, null);

        var paymentAfter = JsonSerializer.Deserialize<PaymentV2FinancialSnapshot>(JsonSerializer.Serialize(paid))!;
        var refundAfter = JsonSerializer.Deserialize<PaymentV2RefundReceipt>(JsonSerializer.Serialize(receipt))!;
        var allocation = Assert.Single(Assert.Single(paymentAfter.Sellers).Slices);
        Assert.Equal(allocationId, allocation.AllocationId);
        Assert.Equal(new PaymentV2RefundBalance(200, 300, 500), allocation.RefundBalance);
        Assert.Equal(1000L, allocation.RefundBalance!.SucceededMinor
            + allocation.RefundBalance.ReservedOrIndeterminateMinor + allocation.RefundBalance.RemainingMinor);
        Assert.Equal(lookup, refundAfter.Lookup);
        Assert.Equal(receipt.RefundAttemptId, refundAfter.RefundAttemptId);
        Assert.Equal(PaymentV2RefundState.Indeterminate, refundAfter.State);
        Assert.Null(refundAfter.OwnerOutcomeReceiptReference);
        Assert.Null(paymentAfter.NoFinalityEvidence);
        Assert.Equal(Assert.Single(receipt.Slices), Assert.Single(refundAfter.Slices));
    }

    [Fact]
    public void Defaults_distinguish_unknown_from_verified_money_or_definitive_no_debit()
    {
        Assert.Equal(PaymentV2FinancialState.Unknown, default(PaymentV2FinancialState));
        Assert.Equal(PaymentV2RefundState.Unknown, default(PaymentV2RefundState));
        Assert.Equal(PaymentV2RefundSource.Unknown, default(PaymentV2RefundSource));
        var pending = new PaymentV2FinancialSnapshot(1, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            new string('b', 64), "IRR", 0, PaymentV2FinancialState.Indeterminate, null, null,
            [new(Guid.NewGuid(), 1000, null, [])], null);
        var recovered = JsonSerializer.Deserialize<PaymentV2FinancialSnapshot>(JsonSerializer.Serialize(pending))!;
        Assert.Null(Assert.Single(recovered.Sellers).PaidMinor);
        Assert.Null(recovered.OwnerOutcomeReceiptReference);
        Assert.Null(recovered.NoFinalityEvidence);
    }
}
