using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionSelectionEditSessionTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-04T00:00:00Z");

    private static (PromotionConditionNode Node, PromotionConditionSelectionSet Set) CreateSet(string op = "in")
    {
        var versionId = Guid.NewGuid();
        var parent = PromotionConditionNode.CreateGroup(Guid.NewGuid(), versionId, null, 0, "all", Now);
        var node = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), versionId, parent, 0,
            "product_id", op, false, Now);
        return (node, PromotionConditionSelectionSet.Create(Guid.NewGuid(), node, Now));
    }

    [Fact]
    public void Selection_set_has_stable_identity_count_revision_and_scale_limit()
    {
        var (node, set) = CreateSet();
        Assert.Equal(node.NodeId, set.NodeId);
        Assert.Equal(node.PromotionVersionId, set.PromotionVersionId);
        Assert.Equal("product_id", set.ReferenceKind);
        Assert.Equal(500_000, set.MaximumMembers);
        set.ApplyDelta(1, 200, 0);
        Assert.Equal(200, set.MemberCount);
        Assert.Equal(2, set.Revision);
        Assert.Throws<ContractOperationException>(() => set.ApplyDelta(1, 1, 0));
    }

    [Fact]
    public void Equality_target_is_a_single_member_set()
    {
        var (_, set) = CreateSet("eq");
        Assert.Equal(1, set.MaximumMembers);
        set.ApplyDelta(1, 1, 0);
        Assert.Throws<ContractOperationException>(() => set.ApplyDelta(2, 1, 0));
    }

    [Fact]
    public void Cancel_discards_only_the_overlay_and_does_not_change_the_base_set()
    {
        var (_, set) = CreateSet();
        set.ApplyDelta(1, 10, 0);
        var session = PromotionSelectionEditSession.Create(Guid.NewGuid(), set, 8, Now, TimeSpan.FromHours(2));
        session.ApplyDelta(1, 5, 2, Now.AddMinutes(1));
        Assert.Equal(13, session.MemberCount);
        Assert.Equal(10, set.MemberCount);
        session.Cancel(2, Now.AddMinutes(2));
        Assert.Equal("cancelled", session.State);
        Assert.Equal(10, set.MemberCount);
        Assert.Throws<ContractOperationException>(() => session.ApplyDelta(2, 1, 0, Now.AddMinutes(3)));
    }

    [Fact]
    public void Confirm_requires_both_base_revisions_and_the_latest_session_revision()
    {
        var (_, set) = CreateSet();
        var session = PromotionSelectionEditSession.Create(Guid.NewGuid(), set, 8, Now, TimeSpan.FromHours(2));
        session.ApplyDelta(1, 3, 0, Now.AddMinutes(1));
        Assert.Throws<ContractOperationException>(() => session.Confirm(2, 9, 1, Now.AddMinutes(2)));
        Assert.Throws<ContractOperationException>(() => session.Confirm(1, 8, 1, Now.AddMinutes(2)));
        session.Confirm(2, 8, 1, Now.AddMinutes(2));
        Assert.Equal("confirmed", session.State);
        Assert.False(session.IsActiveAt(Now.AddMinutes(3)));
    }

    [Fact]
    public void Expired_sessions_cannot_be_reopened_or_confirmed()
    {
        var (_, set) = CreateSet();
        var session = PromotionSelectionEditSession.Create(Guid.NewGuid(), set, 8, Now, TimeSpan.FromMinutes(1));
        session.Expire(Now.AddMinutes(2));
        Assert.Equal("expired", session.State);
        Assert.Throws<ContractOperationException>(() => session.Confirm(1, 8, 1, Now.AddMinutes(3)));
    }
}
