using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Order.Contracts.Returns;
using Tooba.Order.Contracts.Storefront;
using Tooba.Returns.Domain.Aggregates;
using Tooba.Returns.Domain.ValueObjects;
using Tooba.Returns.Infrastructure.Evaluators;
using Xunit;

namespace Tooba.Returns.Tests.Behavior;

public sealed class HistoricalReturnBasisTests
{
    [Fact]
    public void ActualPaymentDestinationsMustReconcileIndividually()
    {
        var checkout = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var party = Guid.NewGuid();
        var line = Guid.NewGuid();
        var reservation = Guid.NewGuid();
        var tax = Guid.NewGuid();
        var method = Guid.NewGuid();
        var order = new OrderReturnContextSnapshot(seller, checkout, party, Guid.NewGuid(), true, "IRR",
            [new OrderReturnLineSnapshot(line, 3, 999, "IRR", reservation)]);
        var original = new OrderHistoricalFinancialLine(line, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            OrderHistoricalLineKind.PaidItem, new(Guid.NewGuid(), 0, 3, 1), 10, 0, 10,
            [new OrderHistoricalTaxSlice(tax, Guid.NewGuid(), "r1", "tax-owner-policy", "Taxable", 10, 2)],
            null, null, reservation, "stock-owner-receipt");
        var sellerHistory = new OrderHistoricalSellerFinancialSnapshot(seller, party, "seller-fingerprint", 12,
            [original], [], [], [], []);
        var history = new OrderHistoricalFinancialSnapshot(1, checkout, Guid.NewGuid(), 1,
            new OrderPromotionIntentScope("dev", "marketplace", "tenant", Guid.NewGuid(), "IR"),
            "accepted", "payable", "snapshot", "IRR", 0, 1, "policy", method,
            DateTimeOffset.UnixEpoch, true, null, [sellerHistory], []);
        var money = new OrderHistoricalPaidSlice(Guid.NewGuid(), line, null, null, null, 10);
        var taxMoney = new OrderHistoricalPaidSlice(Guid.NewGuid(), line, null, null, tax, 2);
        var paidSeller = new OrderHistoricalPaidSellerAllocation(seller, 12, [money, taxMoney]);
        var payment = new OrderHistoricalPaymentEvidence(checkout, method, "IRR", 0, "snapshot",
            Guid.NewGuid(), Guid.NewGuid(), "payment-receipt", "payment-fingerprint", false, [paidSeller]);
        var result = new OrderHistoricalFinancialReadResult(OrderHistoricalFinancialStatus.VerifiedV2, history, payment);

        var basis = HistoricalReturnBasisReader.Validate(order, result);
        Assert.Equal(HistoricalReturnBasisStatus.Verified, basis.Status);
        Assert.Equal(10L, basis.PaidSeller!.Slices.Single(x => x.TaxSliceId is null).PaidMinor);
        Assert.Equal(HistoricalReturnBasisStatus.Denied, HistoricalReturnBasisReader.Validate(order,
            result with { Payment = null }).Status);
        var substituted = payment with { Sellers = [paidSeller with { Slices = [money with { PaidMinor = 12 }] }] };
        Assert.Equal(HistoricalReturnBasisStatus.Denied,
            HistoricalReturnBasisReader.Validate(order, result with { Payment = substituted }).Status);
        Assert.Equal(HistoricalReturnBasisStatus.Denied, HistoricalReturnBasisReader.Validate(order,
            result with { Payment = payment with { AcceptedSnapshotFingerprint = "foreign" } }).Status);
        Assert.Equal(HistoricalReturnBasisStatus.Legacy, HistoricalReturnBasisReader.Validate(order,
            new(OrderHistoricalFinancialStatus.Legacy, null, null)).Status);
    }

    [Fact]
    public void HistoricalCaseKeepsPaidClaimAndReviewPrefixWithoutUnitPrice()
    {
        var lineId = Guid.NewGuid();
        var original = new HistoricalReturnLinePlan(lineId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "stock-receipt", null, null, 0, 1, 3, 2,
            [new(0, 1), new(2, 1)], [new(Guid.NewGuid(), 10)]);
        var plan = new HistoricalReturnPlan(Guid.NewGuid(), Guid.NewGuid(), "snapshot", "seller", "paid",
            Guid.NewGuid(), Guid.NewGuid(), "IRR", 0, Guid.NewGuid(), 1, "original-policy", "d03", "d06",
            HistoricalReturnResidualRule.FloorCumulative, [original]);
        var request = ReturnRequest.CreateHistorical(Guid.NewGuid(), Guid.NewGuid, Guid.NewGuid(), Guid.NewGuid(),
            "case-key", null, plan, DateTimeOffset.UnixEpoch);
        Assert.Equal(7m, request.RefundAmount);
        Assert.Equal(0m, request.Items.Single().UnitPriceSnapshot);
        var stored = HistoricalReturnPlan.Decode(request.HistoricalAllocationEvidence!);
        Assert.Equal(3m, stored.ReviewedMoney(lineId, 1m));
        Assert.Equal(7m, stored.ReviewedMoney(lineId, 2m));
        Assert.Throws<ContractOperationException>(() => request.Approve(Guid.NewGuid(), DateTimeOffset.UnixEpoch));
        Assert.Throws<ContractOperationException>(() => request.BeginRefundAttempt(Guid.NewGuid(), Guid.NewGuid(), "legacy", DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void OriginalGiftIsZeroMoneyNotItsEconomicValue()
    {
        var gift = new HistoricalReturnLinePlan(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "gift-stock", Guid.NewGuid(), Guid.NewGuid(), 0, 1, 1, 1, [new(0, 1)], []);
        Assert.Equal(0L, gift.AmountFor(1, HistoricalReturnResidualRule.FloorCumulative));
        Assert.Throws<ArgumentException>(() => (gift with { PaidSlices = [new(Guid.NewGuid(), 1)] })
            .AmountFor(1, HistoricalReturnResidualRule.FloorCumulative));
    }
}
