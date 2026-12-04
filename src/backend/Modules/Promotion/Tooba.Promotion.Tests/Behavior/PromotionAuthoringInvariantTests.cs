using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionAuthoringInvariantTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    [Fact]
    public void Composable_draft_is_not_executable_or_mutable_via_legacy_methods()
    {
        var draft = PromotionDefinition.CreateComposableDraft(Guid.NewGuid(), "Draft", null, Now, null, Now);
        Assert.Equal((short)1, draft.RuleSchemaVersion);
        Assert.False(draft.IsEffectiveAt(Now));
        Assert.Equal(0m, draft.ComputeDiscount(100m, "IRR"));
        Assert.Throws<ContractOperationException>(() => draft.Activate(Now));
        Assert.Throws<ContractOperationException>(() => draft.Expire(Now));
        Assert.Throws<ContractOperationException>(() => draft.Change("Legacy", 1, Now));
        Assert.Equal(Tooba.Promotion.Domain.ValueObjects.PromotionStatus.Draft, draft.Status);
    }

    [Fact]
    public void Abandoned_or_stale_draft_cannot_be_mutated()
    {
        var version = PromotionVersion.CreateDraft(Guid.NewGuid(), Guid.NewGuid(), 1, Now);
        version.AdvanceRevision(1, Now);
        Assert.Equal(2L, version.Revision);
        Assert.Equal(PromotionErrorCodes.AuthoringRevisionConflict,
            Assert.Throws<ContractOperationException>(() => version.AdvanceRevision(1, Now)).Code);
        Assert.Equal(2L, version.Revision);
        version.Abandon(2, Now);
        Assert.Equal("abandoned", version.State);
        Assert.Equal(PromotionErrorCodes.AuthoringRevisionConflict,
            Assert.Throws<ContractOperationException>(() => version.AdvanceRevision(3, Now)).Code);
        Assert.Equal(3L, version.Revision);
    }

    [Fact]
    public void Node_parent_must_belong_to_same_version_and_be_a_group()
    {
        var version = Guid.NewGuid();
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "all", Now);
        Assert.Throws<ContractOperationException>(() => PromotionConditionNode.CreateGroup(Guid.NewGuid(), Guid.NewGuid(), root, 0, "all", Now));
        var child = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, root, 0, "brand_id", "in", false, Now);
        Assert.Throws<ContractOperationException>(() => PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, child, 0, "all", Now));
        Assert.Throws<ContractOperationException>(() => PromotionConditionSelectionSet.Create(Guid.NewGuid(), root, Now));
        var set = PromotionConditionSelectionSet.Create(Guid.NewGuid(), child, Now);
        Assert.Throws<ContractOperationException>(() => PromotionConditionMember.Create(set, Guid.Empty));
        Assert.Equal(set.SelectionSetId, PromotionConditionMember.Create(set, Guid.NewGuid()).SelectionSetId);
    }

    [Fact]
    public void Not_group_is_unary_and_predicates_cannot_accept_children()
    {
        var version = Guid.NewGuid();
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "all", Now);
        root.RequireAppendChild(false);
        root.RequireAppendChild(true);
        var not = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, root, 0, "not", Now);
        not.RequireAppendChild(false);
        Assert.Equal(PromotionErrorCodes.CampaignValidation,
            Assert.Throws<ContractOperationException>(() => not.RequireAppendChild(true)).Code);
        var target = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, not, 0, "brand_id", "eq", false, Now);
        Assert.Throws<ContractOperationException>(() => target.RequireAppendChild(false));
    }

    [Fact]
    public void Version_node_capacity_includes_root_and_excludes_membership_rows()
    {
        var version = PromotionVersion.CreateDraft(Guid.NewGuid(), Guid.NewGuid(), 1, Now);
        version.RequireConditionNodeCapacity(255, 1);
        version.RequireConditionNodeCapacity(1, 255);
        foreach (var (existing, additional) in new[] { (256, 1), (255, 2), (-1, 1), (1, 0), (1, int.MaxValue) })
        {
            Assert.Equal(PromotionErrorCodes.CampaignValidation,
                Assert.Throws<ContractOperationException>(() => version.RequireConditionNodeCapacity(existing, additional)).Code);
        }
        Assert.Equal(1L, version.Revision);
        version.Abandon(1, Now);
        Assert.Throws<ContractOperationException>(() => version.RequireConditionNodeCapacity(1, 1));
    }

    [Fact]
    public void Direct_reference_cardinality_and_depth_are_bounded()
    {
        var version = Guid.NewGuid();
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "all", Now);
        var single = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, root, 0, "brand_id", "eq", false, Now);
        single.RequireMembershipCount(0);
        single.RequireMembershipCount(1);
        Assert.Throws<ContractOperationException>(() => single.RequireMembershipCount(2));
        var multi = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, root, 1, "product_id", "in", false, Now);
        multi.RequireMembershipCount(500000);
        multi.ApplyMembershipDelta(500000, 0);
        multi.ApplyMembershipDelta(2, 200);
        Assert.Equal(499802, multi.MemberCount);
        Assert.Throws<ContractOperationException>(() => multi.ApplyMembershipDelta(0, 500000));
        Assert.Equal(499802, multi.MemberCount);
        single.ApplyMembershipDelta(1, 0);
        Assert.Throws<ContractOperationException>(() => single.ApplyMembershipDelta(1, 0));
        Assert.Equal(1, single.MemberCount);
        Assert.Throws<ContractOperationException>(() => PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, root, 2, "brand_id", "in", true, Now));
        for (int depth = 2; depth <= 8; depth++)
            root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, root, 0, "all", Now);
        Assert.Throws<ContractOperationException>(() => PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, root, 0, "all", Now));
    }
}
