using Tooba.Returns.Domain.ValueObjects;
using Tooba.Returns.Application.ReturnRequests.Models;
using Xunit;

namespace Tooba.Returns.Tests.Behavior;

public sealed class HistoricalReturnReoccupationTests
{
    [Fact]
    public void CorrectionReacquiresExactOriginalIntervalOrConflicts()
    {
        var line = new HistoricalReturnLinePlan(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "stock", null, null, 0, 1, 3, 1, [new(0, 1)], [new(Guid.NewGuid(), 10)]);
        var plan = new HistoricalReturnPlan(Guid.NewGuid(), Guid.NewGuid(), "H2", "seller", "payment",
            Guid.NewGuid(), Guid.NewGuid(), "IRR", 0, Guid.NewGuid(), 1, "policy", "D03", "D06",
            HistoricalReturnResidualRule.FloorCumulative, [line]);
        var sibling = plan with { Lines = [line with { Intervals = [new(1, 1)] }] };
        plan.EnsureCanReoccupy([sibling]);
        Assert.Equal(3L, plan.TotalMinor());
        Assert.Throws<ArgumentException>(() => plan.EnsureCanReoccupy([plan]));
        Assert.Throws<ArgumentException>(() => plan.EnsureCanReoccupy([sibling with { PolicyVersion = 2 }]));
        Assert.Throws<ArgumentException>(() => plan.EnsureCanReoccupy([sibling, sibling]));
    }
    [Fact]
    public void HistoricalRejectedCaseUsesNoEffectCorrectionPrerequisites()
    {
        var now = DateTimeOffset.UnixEpoch;
        var snapshot = new ReturnSnapshot(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), ReturnRequestStatus.Rejected, "review", "IRR", 3m, null,
            RefundDestination.OriginalPayment, now, now, [], [],
            EffectiveDecision: "Reject", HistoricalMoney: true);
        Assert.True(ReturnCorrectionPolicy.Describe(snapshot).CanReopenForReview);
        Assert.False(ReturnCorrectionPolicy.Describe(snapshot with { Origin = ReturnOrigin.CourierOrigin }).CanReopenForReview);
    }
}
