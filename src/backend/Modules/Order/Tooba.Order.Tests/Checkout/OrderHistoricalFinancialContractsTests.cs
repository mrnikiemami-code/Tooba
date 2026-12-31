using System.Text.Json;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Order.Contracts.Storefront;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class OrderHistoricalFinancialContractsTests
{
    [Fact]
    public void H2_roundtrip_keeps_accepted_gift_and_actual_payment_distinct()
    {
        // Contract fixture only; neither a producer nor evidence of actual payment/permission.
        var checkout = Guid.NewGuid();
        var sellerOrder = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var paidLine = Guid.NewGuid();
        var giftLine = Guid.NewGuid();
        var group = Guid.NewGuid();
        var benefit = Guid.NewGuid();
        var row = Guid.NewGuid();
        var originalCommitment = Guid.NewGuid();
        var effectiveCommitment = Guid.NewGuid();
        var taxId = Guid.NewGuid();
        var hash = new string('a', 64);
        var quantity = new OrderHistoricalQuantity(Guid.NewGuid(), 2, 150, 25);
        var gift = new OrderHistoricalGiftBinding(1, benefit, row, originalCommitment, effectiveCommitment,
            seller, null, null, null, null, "approved-owner", 300);
        var tax = new OrderHistoricalTaxSlice(taxId, Guid.NewGuid(), "4", "original-tax-policy", "Taxable", 899, 90);
        var paid = new OrderHistoricalFinancialLine(paidLine, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            OrderHistoricalLineKind.PaidItem, quantity, 1000, 101, 899, [tax], null, null, Guid.NewGuid(), "paid-hold");
        var suppliedGift = new OrderHistoricalFinancialLine(giftLine, null, Guid.NewGuid(), null,
            OrderHistoricalLineKind.GiftItem, quantity, 0, 0, 0, [], gift, null, Guid.NewGuid(), "gift-hold");
        var shipping = new OrderHistoricalShippingCharge(group, Guid.NewGuid(), "carrier", "7", 200, 0, 200,
            [paidLine], []);
        var slice = new OrderHistoricalAwardSlice(Guid.NewGuid(), 0, 0, Guid.NewGuid(), OrderHistoricalAwardDimension.Merchandise,
            paidLine, null, null, null, null, 2, 0, 50, 101, hash);
        var captured = new OrderHistoricalSellerFinancialSnapshot(sellerOrder, seller, hash, 1189,
            [paid, suppliedGift], [shipping], [], [slice], []);
        var claim = new OrderHistoricalClaimBinding(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, hash, hash,
            Guid.NewGuid(), Guid.NewGuid(), hash);
        var accepted = new OrderHistoricalFinancialSnapshot(1, checkout, Guid.NewGuid(), 3,
            new("deployment", "Marketplace", "tenant", Guid.NewGuid(), "IR"), "acceptance", hash, hash,
            "IRR", 0, 7, hash, Guid.NewGuid(), DateTimeOffset.Parse("2026-12-31T08:00:00Z"),
            false, claim, [captured], []);
        var payment = new OrderHistoricalPaymentEvidence(checkout, accepted.PaymentMethodId, "IRR", 0, hash,
            Guid.NewGuid(), Guid.NewGuid(), "actual-owner-receipt",
            hash, false, [new(sellerOrder, 1189,
                [new(Guid.NewGuid(), paidLine, null, null, null, 899),
                 new(Guid.NewGuid(), paidLine, null, null, taxId, 90),
                 new(Guid.NewGuid(), null, group, null, null, 200)])]);
        var pending = new OrderHistoricalFinancialReadResult(OrderHistoricalFinancialStatus.VerifiedV2, accepted, null);
        var paidResult = pending with { Payment = payment };

        var pendingAfter = JsonSerializer.Deserialize<OrderHistoricalFinancialReadResult>(JsonSerializer.Serialize(pending))!;
        var paidAfter = JsonSerializer.Deserialize<OrderHistoricalFinancialReadResult>(JsonSerializer.Serialize(paidResult))!;
        Assert.Null(pendingAfter.Payment);
        Assert.Equal(accepted.SnapshotFingerprint, paidAfter.History!.SnapshotFingerprint);
        Assert.Equal(pendingAfter.History!.SnapshotFingerprint, paidAfter.History.SnapshotFingerprint);
        Assert.Equal(claim, paidAfter.History.Claim);
        var snapshot = Assert.Single(paidAfter.History.Sellers);
        Assert.Equal(1189L, snapshot.PayableMinor);
        Assert.Equal(quantity, snapshot.Lines[0].Quantity);
        Assert.Equal(tax, Assert.Single(snapshot.Lines[0].Taxes));
        Assert.Equal(gift, snapshot.Lines[1].Gift);
        Assert.Equal(0L, snapshot.Lines[1].NetMinor);
        Assert.Null(snapshot.Lines[1].PriceId);
        Assert.Equal(slice, Assert.Single(snapshot.AwardSlices));
        var allocation = Assert.Single(paidAfter.Payment!.Sellers);
        Assert.Equal(1189L, allocation.Slices.Sum(x => x.PaidMinor));
        Assert.DoesNotContain(allocation.Slices, x => x.OrderLineId == giftLine);
    }

    [Fact]
    public void Default_status_is_not_legacy_or_verified()
    {
        Assert.Equal(OrderHistoricalFinancialStatus.Unavailable, default(OrderHistoricalFinancialStatus));
        Assert.Equal(OrderHistoricalFinancialReadScope.Unknown, default(OrderHistoricalFinancialReadScope));
        var unavailable = new OrderHistoricalFinancialReadResult(default, null, null);
        Assert.Null(unavailable.History);
        Assert.Null(unavailable.Payment);
    }
}
