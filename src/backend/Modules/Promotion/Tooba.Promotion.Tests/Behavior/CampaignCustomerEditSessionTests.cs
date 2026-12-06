using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCustomerEditSessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 0, 0, 0, TimeSpan.Zero);
    private static CommercialCampaign Campaign() =>
        CommercialCampaign.CreateDraft(Guid.NewGuid(), Guid.NewGuid(), "Test", Now, null, Now);

    [Fact]
    public void New_criterion_is_staged_without_a_committed_set()
    {
        var campaign = Campaign();
        var id = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var edit = CampaignCustomerEditSession.Create(id, actor, campaign, "include", Guid.NewGuid(), null, Now);
        Assert.Equal(id, edit.SelectionSetId);
        Assert.Equal(actor, edit.ActorUserId);
        Assert.Equal(0L, edit.BaseSetRevision);
        edit.ApplyDelta(1, 15_000, 0, Now.AddMinutes(1));
        Assert.Equal(15_000, edit.MemberCount);
        edit.Cancel(2, Now.AddMinutes(2));
        Assert.True(edit.IsReplay("cancelled", 2));
        Assert.False(edit.IsReplay("confirmed", 2));
        Assert.Equal(1L, campaign.Revision);
    }

    [Fact]
    public void Existing_set_is_unchanged_until_commit_and_stale_campaign_is_rejected()
    {
        var campaign = Campaign();
        var criterion = Guid.NewGuid();
        var set = CampaignCustomerSelectionSet.Create(Guid.NewGuid(), campaign, "exclude", criterion, Now);
        set.ApplyCommittedDelta(1, 20, 0);
        var edit = CampaignCustomerEditSession.Create(Guid.NewGuid(), Guid.NewGuid(), campaign, "exclude", criterion, set, Now);
        edit.ApplyDelta(1, 5, 2, Now.AddMinutes(1));
        Assert.Equal(20, set.MemberCount);
        Assert.Equal(23, edit.MemberCount);
        Assert.Throws<ContractOperationException>(() => edit.Confirm(2, campaign, set, 4, 2, Now.AddMinutes(2)));
        campaign.AdvanceRevision(1, Now.AddMinutes(2));
        Assert.Throws<ContractOperationException>(() => edit.Confirm(2, campaign, set, 5, 2, Now.AddMinutes(3)));
        edit.Cancel(2, Now.AddMinutes(3));
        Assert.Equal(20, set.MemberCount);
    }

    [Fact]
    public void Confirm_is_revision_bound_and_terminal_replay_is_exact()
    {
        var campaign = Campaign();
        var edit = CampaignCustomerEditSession.Create(Guid.NewGuid(), Guid.NewGuid(), campaign, "include", Guid.NewGuid(), null, Now);
        edit.ApplyDelta(1, 2, 0, Now.AddMinutes(1));
        Assert.Throws<ContractOperationException>(() => edit.Confirm(1, campaign, null, 2, 0, Now.AddMinutes(2)));
        edit.Confirm(2, campaign, null, 2, 0, Now.AddMinutes(2));
        Assert.True(edit.IsReplay("confirmed", 2));
        Assert.False(edit.IsReplay("confirmed", 1));
        Assert.Throws<ContractOperationException>(() => edit.Cancel(3, Now.AddMinutes(3)));
    }

    [Fact]
    public void Expiry_is_terminal_and_advances_revision_only_once()
    {
        var campaign = Campaign();
        var session = CampaignCustomerEditSession.Create(Guid.NewGuid(), Guid.NewGuid(), campaign, "include", Guid.NewGuid(), null, Now);
        session.ApplyDelta(1, 15000, 0, Now.AddMinutes(1));
        session.Expire(Now.AddHours(2));
        Assert.Equal("expired", session.State);
        Assert.Equal(3L, session.Revision);
        Assert.Equal(Now.AddHours(2), session.ClosedAt);
        session.Expire(Now.AddHours(3));
        Assert.Equal(3L, session.Revision);
        Assert.Throws<ContractOperationException>(() => session.ApplyDelta(3, 1, 0, Now.AddHours(3)));
        Assert.Equal(1L, campaign.Revision);
    }

    [Fact]
    public void Expiry_and_invalid_scope_are_rejected()
    {
        var campaign = Campaign();
        var criterion = Guid.NewGuid();
        var set = CampaignCustomerSelectionSet.Create(Guid.NewGuid(), campaign, "include", criterion, Now);
        Assert.Throws<ContractOperationException>(() =>
            CampaignCustomerEditSession.Create(Guid.NewGuid(), Guid.NewGuid(), campaign, "exclude", criterion, set, Now));
        var edit = CampaignCustomerEditSession.Create(Guid.NewGuid(), Guid.NewGuid(), campaign, "include", criterion, set, Now);
        Assert.Throws<ContractOperationException>(() => edit.ApplyDelta(1, 500_001, 0, Now.AddMinutes(1)));
        Assert.False(edit.IsActiveAt(Now.AddHours(2)));
        Assert.Throws<ContractOperationException>(() => edit.Confirm(1, campaign, set, 0, 0, Now.AddHours(2)));
        edit.Expire(Now.AddHours(2));
        Assert.Equal("expired", edit.State);
    }
}
