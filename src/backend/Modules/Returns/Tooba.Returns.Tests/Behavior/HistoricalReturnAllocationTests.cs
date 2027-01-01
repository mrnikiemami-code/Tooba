using Tooba.Returns.Domain.ValueObjects;
using Xunit;

namespace Tooba.Returns.Tests.Behavior;

public sealed class HistoricalReturnAllocationTests
{
    [Theory]
    [InlineData(HistoricalReturnResidualRule.FloorCumulative, 3, 3, 4)]
    [InlineData(HistoricalReturnResidualRule.NearestCumulative, 3, 4, 3)]
    public void ThreePartialReturnsExhaustExactlyOriginalPaidMinor(HistoricalReturnResidualRule rule,
        long first, long second, long third)
    {
        var paid = new HistoricalReturnPaidSlice(Guid.NewGuid(), 10);
        var occupied = new List<HistoricalReturnInterval>();
        var results = new List<long>();
        for (var i = 0; i < 3; i++)
        {
            var next = HistoricalReturnAllocation.Reserve(3, 1, 1, occupied);
            results.Add(HistoricalReturnAllocation.Calculate(3, 1, next, [paid], rule).Single().Minor);
            occupied.AddRange(next);
        }
        Assert.Equal(new[] { first, second, third }, results);
        Assert.Equal(10L, results.Sum());
        Assert.Throws<ArgumentException>(() => HistoricalReturnAllocation.Reserve(3, 1, 1, occupied));
    }

    [Fact]
    public void ReleasedGapDoesNotChangeSurvivingIntervalOrItsMoney()
    {
        var paid = new HistoricalReturnPaidSlice(Guid.NewGuid(), 10);
        var surviving = new HistoricalReturnInterval(1, 1);
        var intervals = HistoricalReturnAllocation.Reserve(3, 1, 2, [surviving]);
        Assert.Equal(new[] { new HistoricalReturnInterval(0, 1), new HistoricalReturnInterval(2, 1) }, intervals);
        var result = HistoricalReturnAllocation.Calculate(3, 1, intervals, [paid],
            HistoricalReturnResidualRule.FloorCumulative);
        Assert.Equal(7L, result.Sum(x => x.Minor));
        Assert.Equal(3L, HistoricalReturnAllocation.Calculate(3, 1, [surviving], [paid],
            HistoricalReturnResidualRule.FloorCumulative).Single().Minor);
    }

    [Fact]
    public void UnknownRuleOverlapStepOrFabricatedAllocationRefused()
    {
        Assert.Throws<ArgumentException>(() => HistoricalReturnAllocation.ToNative(0.125m, 2, 1));
        Assert.Throws<ArgumentException>(() => HistoricalReturnAllocation.ToNative(0.15m, 2, 10));
        Assert.Equal(20L, HistoricalReturnAllocation.ToNative(0.2m, 2, 10));
        Assert.Throws<ArgumentException>(() => HistoricalReturnAllocation.Reserve(10, 1, 1,
            [new(0, 2), new(1, 2)]));
        Assert.Throws<ArgumentException>(() => HistoricalReturnAllocation.Calculate(3, 1, [new(0, 1)],
            [new(Guid.Empty, 1)], HistoricalReturnResidualRule.FloorCumulative));
        Assert.Throws<ArgumentException>(() => HistoricalReturnAllocation.Calculate(3, 1, [new(0, 1)],
            [new(Guid.NewGuid(), 1)], HistoricalReturnResidualRule.Unknown));
    }

    [Fact]
    public void LargeOriginalAndMultipleSlicesConserveEachIndependentAllocation()
    {
        var a = new HistoricalReturnPaidSlice(Guid.NewGuid(), long.MaxValue);
        var b = new HistoricalReturnPaidSlice(Guid.NewGuid(), 7);
        var intervals = new[] { new HistoricalReturnInterval(0, 1), new HistoricalReturnInterval(1, long.MaxValue - 1) };
        var result = HistoricalReturnAllocation.Calculate(long.MaxValue, 1, intervals, [a, b],
            HistoricalReturnResidualRule.NearestCumulative);
        Assert.Equal(a.PaidMinor, result.Where(x => x.AllocationId == a.AllocationId).Sum(x => x.Minor));
        Assert.Equal(b.PaidMinor, result.Where(x => x.AllocationId == b.AllocationId).Sum(x => x.Minor));
    }
}
