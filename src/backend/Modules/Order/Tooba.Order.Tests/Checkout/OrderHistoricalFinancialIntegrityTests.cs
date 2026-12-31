using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Checkout.Persistence;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class OrderHistoricalFinancialIntegrityTests
{
    private static readonly string Hash = new('a', 64);
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-12-31T08:00:00Z");
    private const long Payable = 2190;

    [Fact]
    public void Original_complete_snapshot_is_canonical_and_verifies_after_reordered_rows()
    {
        var raw = Fixture();
        var ids = Ids(raw);
        var captured = OrderHistoricalFinancialIntegrity.CaptureAtCreation(raw, ids, Payable, 100)!;
        Assert.NotNull(captured);
        Assert.Equal(64, captured.SnapshotFingerprint.Length);
        var reordered = captured with
        {
            Sellers = captured.Sellers.Reverse().Select(s => s with
            {
                Lines = s.Lines.Reverse().ToArray(),
                AwardSlices = s.AwardSlices.Reverse().ToArray(),
                FundingShares = s.FundingShares.Reverse().ToArray()
            }).ToArray(),
            FundingRounding = captured.FundingRounding.Reverse().ToArray()
        };
        Assert.True(OrderHistoricalFinancialIntegrity.VerifyPersisted(reordered, captured.SnapshotFingerprint,
            ids.Reverse().ToArray(), Payable, 100));
        Assert.Equal(0L, captured.Sellers.SelectMany(s => s.Lines).Single(l => l.Gift is not null).NetMinor);
    }

    [Fact]
    public void Missing_seller_or_stored_digest_cannot_be_certified_from_surviving_rows()
    {
        var raw = Fixture();
        var ids = Ids(raw);
        var captured = OrderHistoricalFinancialIntegrity.CaptureAtCreation(raw, ids, Payable, 100)!;
        var missing = captured with { Sellers = [captured.Sellers[0]] };
        Assert.False(OrderHistoricalFinancialIntegrity.VerifyPersisted(missing, captured.SnapshotFingerprint, ids, Payable, 100));
        Assert.False(OrderHistoricalFinancialIntegrity.VerifyPersisted(captured, "", ids, Payable, 100));
        Assert.False(OrderHistoricalFinancialIntegrity.VerifyPersisted(captured, captured.SnapshotFingerprint, ids, Payable + 1, 100));
        Assert.Null(OrderHistoricalFinancialIntegrity.CaptureAtCreation(raw, ids, Payable, 1));
    }

    [Fact]
    public void Unchanged_totals_do_not_allow_replacing_historical_tax_policy()
    {
        var raw = Fixture();
        var ids = Ids(raw);
        var captured = OrderHistoricalFinancialIntegrity.CaptureAtCreation(raw, ids, Payable, 100)!;
        var target = captured.Sellers[0];
        var line = target.Lines[0];
        var modified = target with
        {
            Lines = target.Lines.Select(l => l.OrderLineId != line.OrderLineId ? l : l with
            { Taxes = [l.Taxes[0] with { PolicyReference = "later-policy" }] }).ToArray()
        };
        var tampered = captured with
        { Sellers = captured.Sellers.Select(s => s.SellerOrderId == target.SellerOrderId ? modified : s).ToArray() };
        Assert.False(OrderHistoricalFinancialIntegrity.VerifyPersisted(tampered, captured.SnapshotFingerprint, ids, Payable, 100));
    }

    [Fact]
    public void Missing_award_or_funding_row_and_duplicate_share_deny_capture()
    {
        var raw = Fixture();
        var ids = Ids(raw);
        var first = raw.Sellers[0];
        Assert.Null(OrderHistoricalFinancialIntegrity.CaptureAtCreation(raw with
        { Sellers = [first with { AwardSlices = first.AwardSlices.Take(1).ToArray() }, raw.Sellers[1]] },
            ids, Payable, 100));
        Assert.Null(OrderHistoricalFinancialIntegrity.CaptureAtCreation(raw with
        { Sellers = [first with { FundingShares = [first.FundingShares[0]] }, raw.Sellers[1]] },
            ids, Payable, 100));
        Assert.Null(OrderHistoricalFinancialIntegrity.CaptureAtCreation(raw with
        { Sellers = [first with { FundingShares = [first.FundingShares[0], first.FundingShares[0], first.FundingShares[1]] }, raw.Sellers[1]] },
            ids, Payable, 100));
        Assert.Null(OrderHistoricalFinancialIntegrity.CaptureAtCreation(raw with { FundingRounding = [] }, ids, Payable, 100));
    }

    [Fact]
    public void Missing_tax_is_not_zero_and_negative_quote_cannot_carry_a_positive_claim()
    {
        var raw = Fixture();
        var ids = Ids(raw);
        var first = raw.Sellers[0];
        var missing = first with { Lines = [first.Lines[0], first.Lines[1] with { Taxes = [] }] };
        Assert.Null(OrderHistoricalFinancialIntegrity.CaptureAtCreation(raw with { Sellers = [missing, raw.Sellers[1]] }, ids, Payable, 100));
        Assert.Null(OrderHistoricalFinancialIntegrity.CaptureAtCreation(raw with { IsNoEligible = true }, ids, Payable, 100));
    }

    private static Guid[] Ids(OrderHistoricalFinancialSnapshot h) => h.Sellers.Select(s => s.SellerOrderId).ToArray();

    private static OrderHistoricalFinancialSnapshot Fixture()
    {
        // Synthetic original owner facts ONLY for this isolated codec test. No payment, reserve, DB or permission.
        var sellerA = Guid.NewGuid();
        var sellerB = Guid.NewGuid();
        var revision = Guid.NewGuid();
        var claim = new OrderHistoricalClaimBinding(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, Hash, Hash,
            Guid.NewGuid(), revision, Hash);
        var benefit = Guid.NewGuid();
        var giftBenefit = Guid.NewGuid();
        var giftRow = Guid.NewGuid();
        var qty = new OrderHistoricalQuantity(Guid.NewGuid(), 2, 150, 25);
        OrderHistoricalTaxSlice Tax(long basis, long minor) =>
            new(Guid.NewGuid(), Guid.NewGuid(), "4", "original-owner-tax-policy", minor == 0 ? "Exempt" : "Taxable", basis, minor);
        OrderHistoricalFinancialLine Paid(long discount, long tax) =>
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), OrderHistoricalLineKind.PaidItem,
                qty, 1000, discount, 1000 - discount, [Tax(1000 - discount, tax)], null, null, Guid.NewGuid(), "paid-hold");
        var paidA = Paid(100, 90);
        var paidB = Paid(0, 100);
        var giftBinding = new OrderHistoricalGiftBinding(1, giftBenefit, giftRow, Guid.NewGuid(), Guid.NewGuid(),
            sellerA, null, null, null, null, "owner-valuation", 201);
        var gift = new OrderHistoricalFinancialLine(Guid.NewGuid(), null, Guid.NewGuid(), null, OrderHistoricalLineKind.GiftItem,
            qty, 0, 0, 0, [Tax(0, 0)], giftBinding, null, Guid.NewGuid(), "gift-hold");
        var shipping = new OrderHistoricalShippingCharge(Guid.NewGuid(), Guid.NewGuid(), "carrier", "3",
            100, 0, 100, [paidA.OrderLineId, gift.OrderLineId], [Tax(100, 0)]);
        var merchandise = new OrderHistoricalAwardSlice(Guid.NewGuid(), 0, 0, benefit, OrderHistoricalAwardDimension.Merchandise,
            paidA.OrderLineId, null, null, null, null, 2, 0, 50, 100, Hash);
        var giftCost = new OrderHistoricalAwardSlice(Guid.NewGuid(), 1, 0, giftBenefit, OrderHistoricalAwardDimension.GiftCost,
            gift.OrderLineId, null, null, giftRow, null, 2, 0, 150, 201, Hash);
        OrderHistoricalFundingShare Funding(int ordinal, OrderHistoricalAwardSlice slice)
        {
            var plan = Guid.NewGuid();
            var allocation = Guid.NewGuid();
            return new(ordinal, slice.AwardOrdinal, plan, allocation, 0, "platform", null, sellerA, slice.AmountMinor,
                slice.GiftRowId, null, null, Hash, new(revision, plan, allocation, slice.Dimension, "platform", null,
                    sellerA, "owner-route", "1", At, At.AddHours(1)));
        }
        var share1 = Funding(1, merchandise);
        var share2 = Funding(2, giftCost);
        var a = new OrderHistoricalSellerFinancialSnapshot(Guid.NewGuid(), sellerA, "", 1090,
            [paidA, gift], [shipping], [], [merchandise, giftCost], [share1, share2]);
        var b = new OrderHistoricalSellerFinancialSnapshot(Guid.NewGuid(), sellerB, "", 1100,
            [paidB], [], [], [], []);
        return new(1, Guid.NewGuid(), Guid.NewGuid(), 4, new("deployment", "Marketplace", "tenant", Guid.NewGuid(), "IR"),
            "accepted", Hash, "", "IRR", 0, 7, Hash, Guid.NewGuid(), At, false, claim, [a, b],
            [new(0, share1.AllocationId, 10000, 100, 0), new(1, share2.AllocationId, 10000, 201, 0)]);
    }
}
