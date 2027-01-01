using Tooba.Returns.Domain.ValueObjects;
using Xunit;

namespace Tooba.Returns.Tests.Behavior;

public sealed class HistoricalReturnShippingTests
{
    [Fact]
    public void ShippingIsOneActualGroupNotALineShareAndOnlyFullAcceptedMembersQualify()
    {
        var l1 = new HistoricalReturnLinePlan(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "stock1",
            null, null, 0, 1, 2, 2, [new(0, 2)], [new(Guid.NewGuid(), 10)]);
        var l2 = new HistoricalReturnLinePlan(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "stock2",
            null, null, 0, 1, 1, 1, [new(0, 1)], [new(Guid.NewGuid(), 7)]);
        var group = new HistoricalReturnShippingPlan(Guid.NewGuid(), Guid.NewGuid(), "accepted-quote",
            [l1.OrderLineId, l2.OrderLineId], [new(Guid.NewGuid(), 6)], null);
        var plan = new HistoricalReturnPlan(Guid.NewGuid(), Guid.NewGuid(), "H2", "seller", "payment", Guid.NewGuid(), Guid.NewGuid(),
            "IRR", 0, Guid.NewGuid(), 1, "D06-policy", "D03", "D06", HistoricalReturnResidualRule.FloorCumulative, [l1, l2], [group]);
        Assert.Equal(23L, plan.TotalMinor());
        Assert.Equal(0m, plan.ReviewedShippingMoney(new Dictionary<Guid, decimal> { [l1.OrderLineId] = 1, [l2.OrderLineId] = 1 }));
        Assert.Equal(6m, plan.ReviewedShippingMoney(new Dictionary<Guid, decimal> { [l1.OrderLineId] = 2, [l2.OrderLineId] = 1 }));
        Assert.Throws<ArgumentException>(() => (plan with { ShippingGroups = [group with
            { PaidSlices = [l1.PaidSlices[0]] }] }).TotalMinor());
    }
}
