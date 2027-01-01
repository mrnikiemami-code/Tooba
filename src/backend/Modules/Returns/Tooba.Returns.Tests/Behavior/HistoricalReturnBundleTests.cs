using Tooba.Returns.Domain.ValueObjects;
using Xunit;

namespace Tooba.Returns.Tests.Behavior;

public sealed class HistoricalReturnBundleTests
{
    [Fact]
    public void CompletePackageRequiresExactFrozenComponentsAndNoParentReservation()
    {
        var componentA = new HistoricalReturnBundleComponent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), 0, 1, 6, Guid.NewGuid(), "inventory-a");
        var componentB = new HistoricalReturnBundleComponent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            componentA.SupplierPartyId, Guid.NewGuid(), 2, 5, 150, Guid.NewGuid(), "inventory-b");
        var bundle = new HistoricalReturnBundlePlan(Guid.NewGuid(), 1, "original-composition", [componentA, componentB]);
        var expected = bundle.Expected(3, 1, ReturnItemCondition.Usable);
        Assert.Equal(2L, expected.Single(x => x.ComponentId == componentA.ComponentId).QuantityScaled);
        Assert.Equal(50L, expected.Single(x => x.ComponentId == componentB.ComponentId).QuantityScaled);
        var proof = bundle.EncodeInspection(3, 1, ReturnItemCondition.Usable, expected.Reverse().ToArray());
        Assert.True(bundle.VerifyInspection(3, 1, ReturnItemCondition.Usable, proof));
        Assert.False(bundle.VerifyInspection(3, 2, ReturnItemCondition.Usable, proof));
        Assert.Throws<ArgumentException>(() => bundle.EncodeInspection(3, 1, ReturnItemCondition.Usable,
            [expected[0], expected[1] with { Condition = ReturnItemCondition.Damaged }]));
        Assert.Throws<ArgumentException>(() => bundle.EncodeInspection(3, 1, ReturnItemCondition.Usable, [expected[0]]));
        var line = new HistoricalReturnLinePlan(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null, null, null,
            0, 1, 3, 1, [new(2, 1)], [new(Guid.NewGuid(), 10)], Bundle: bundle);
        Assert.Equal(4L, line.AmountFor(1, HistoricalReturnResidualRule.FloorCumulative));
        Assert.Throws<ArgumentException>(() => (line with { InventoryReservationId = Guid.NewGuid() })
            .AmountFor(1, HistoricalReturnResidualRule.FloorCumulative));
    }

    [Fact]
    public void NonDivisibleOriginalComponentQuantityCannotBeGuessed()
    {
        var component = new HistoricalReturnBundleComponent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), 0, 1, 10, Guid.NewGuid(), "stock");
        var bundle = new HistoricalReturnBundlePlan(Guid.NewGuid(), 1, "composition", [component]);
        Assert.Throws<ArgumentException>(() => bundle.Expected(3, 1, ReturnItemCondition.Usable));
    }
}
