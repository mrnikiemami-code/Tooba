using Tooba.Returns.Domain.ValueObjects;
using Xunit;

namespace Tooba.Returns.Tests.Behavior;

public sealed class HistoricalReturnTaxAllocationTests
{
    [Fact]
    public void TaxFollowsOriginalCumulativePaidBasisAcrossReleasedGaps()
    {
        var money = new HistoricalReturnPaidSlice(Guid.NewGuid(), 10);
        var tax = new HistoricalReturnTaxPlan(Guid.NewGuid(), Guid.NewGuid(), 10, 4,
            HistoricalTaxAdjustmentRule.Nearest, "original-tax-proof", "original-policy", "original-rule");
        var first = tax.Calculate(3, 1, [new(0, 1)], [money], HistoricalReturnResidualRule.FloorCumulative);
        var survivor = tax.Calculate(3, 1, [new(1, 1)], [money], HistoricalReturnResidualRule.FloorCumulative);
        var gaps = tax.Calculate(3, 1, [new(0, 1), new(2, 1)], [money], HistoricalReturnResidualRule.FloorCumulative);
        Assert.Equal(1L, first.Single().Minor);
        Assert.Equal(1L, survivor.Single().Minor);
        Assert.Equal(3L, gaps.Sum(x => x.Minor));
        Assert.All(gaps, x => Assert.Equal(tax.PaymentAllocationId, x.AllocationId));
        Assert.Equal(4L, gaps.Sum(x => x.Minor) + survivor.Sum(x => x.Minor));
    }

    [Fact]
    public void FullOnlyDeniesPartialAndKeepsOriginalAmountForCompleteClaim()
    {
        var money = new HistoricalReturnPaidSlice(Guid.NewGuid(), 10);
        var tax = new HistoricalReturnTaxPlan(Guid.NewGuid(), Guid.NewGuid(), 10, 4,
            HistoricalTaxAdjustmentRule.FullOnly, "proof", "policy", "rule");
        Assert.Throws<ArgumentException>(() => tax.Calculate(3, 1, [new(0, 1)], [money],
            HistoricalReturnResidualRule.NearestCumulative));
        Assert.Equal(4L, tax.Calculate(3, 1, [new(0, 3)], [money],
            HistoricalReturnResidualRule.NearestCumulative).Single().Minor);
    }
}
