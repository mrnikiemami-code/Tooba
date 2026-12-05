using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCustomerSelectionSetTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 0, 0, 0, TimeSpan.Zero);
    private static CommercialCampaign Campaign() =>
        CommercialCampaign.CreateDraft(Guid.NewGuid(), Guid.NewGuid(), "Test", Now, null, Now);

    [Fact]
    public void Campaign_side_and_criterion_are_independent()
    {
        var campaign = Campaign();
        var criterion = Guid.NewGuid();
        var include = CampaignCustomerSelectionSet.Create(Guid.NewGuid(), campaign, "include", criterion, Now);
        var exclude = CampaignCustomerSelectionSet.Create(Guid.NewGuid(), campaign, "exclude", criterion, Now);
        var another = CampaignCustomerSelectionSet.Create(Guid.NewGuid(), campaign, "include", Guid.NewGuid(), Now);
        var otherCampaign = CampaignCustomerSelectionSet.Create(Guid.NewGuid(), Campaign(), "include", criterion, Now);
        Assert.Equal(campaign.CampaignId, include.CampaignId);
        Assert.Equal(criterion, include.CriterionId);
        Assert.NotEqual(include.Side, exclude.Side);
        Assert.NotEqual(include.CriterionId, another.CriterionId);
        Assert.NotEqual(include.CampaignId, otherCampaign.CampaignId);
        var userId = Guid.NewGuid();
        Assert.Equal(userId, CampaignCustomerSelectionMember.Create(include, userId).CustomerUserId);
        Assert.Equal(exclude.SelectionSetId, CampaignCustomerSelectionMember.Create(exclude, userId).SelectionSetId);
        include.ApplyCommittedDelta(1, 1, 0);
        Assert.Equal(1, include.MemberCount);
        Assert.Equal(0, exclude.MemberCount);
        Assert.Equal(0, another.MemberCount);
        Assert.Equal(0, otherCampaign.MemberCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("other")]
    [InlineData("Include")]
    public void Unknown_side_is_rejected(string side) =>
        Assert.Throws<ContractOperationException>(() =>
            CampaignCustomerSelectionSet.Create(Guid.NewGuid(), Campaign(), side, Guid.NewGuid(), Now));

    [Fact]
    public void Empty_identities_are_rejected()
    {
        var campaign = Campaign();
        Assert.Throws<ContractOperationException>(() =>
            CampaignCustomerSelectionSet.Create(Guid.Empty, campaign, "include", Guid.NewGuid(), Now));
        Assert.Throws<ContractOperationException>(() =>
            CampaignCustomerSelectionSet.Create(Guid.NewGuid(), campaign, "include", Guid.Empty, Now));
        var set = CampaignCustomerSelectionSet.Create(Guid.NewGuid(), campaign, "include", Guid.NewGuid(), Now);
        Assert.Throws<ContractOperationException>(() => CampaignCustomerSelectionMember.Create(set, Guid.Empty));
    }

    [Fact]
    public void Capacity_and_revision_rejections_do_not_mutate()
    {
        var set = CampaignCustomerSelectionSet.Create(Guid.NewGuid(), Campaign(), "exclude", Guid.NewGuid(), Now);
        Assert.Equal(0, set.MemberCount);
        Assert.Equal(1L, set.Revision);
        set.ApplyCommittedDelta(1, 15_000, 0);
        set.ApplyCommittedDelta(2, 485_000, 0);
        Assert.Equal(500_000, set.MemberCount);
        Assert.Equal(3L, set.Revision);
        Assert.Throws<ContractOperationException>(() => set.ApplyCommittedDelta(2, 0, 1));
        Assert.Throws<ContractOperationException>(() => set.ApplyCommittedDelta(3, 1, 0));
        Assert.Throws<ContractOperationException>(() => set.ApplyCommittedDelta(3, int.MaxValue, 0));
        Assert.Throws<ContractOperationException>(() => set.ApplyCommittedDelta(3, -1, 0));
        Assert.Throws<ContractOperationException>(() => set.ApplyCommittedDelta(3, 0, 500_001));
        Assert.Equal(500_000, set.MemberCount);
        Assert.Equal(3L, set.Revision);
        set.ApplyCommittedDelta(3, 0, 500_000);
        Assert.Equal(0, set.MemberCount);
        Assert.Equal(4L, set.Revision);
    }
}
