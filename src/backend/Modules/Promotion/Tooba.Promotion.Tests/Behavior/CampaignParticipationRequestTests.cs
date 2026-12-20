using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Events;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

/// <summary>
/// Focused domain facts for the seller participation lifecycle: creation invariants, open/expiry
/// classification, accept/decline gating, and material-change supersession. The connected HTTP
/// behaviour lives in the real DEV walkthrough evidence.
/// </summary>
public sealed class CampaignParticipationRequestTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly DateTimeOffset Deadline = Now.AddDays(2);

    private static CampaignParticipationRequest NewRequest(
        DateTimeOffset? deadline = null,
        IEnumerable<string>? roles = null,
        DateTimeOffset? effectiveTo = null) =>
        CampaignParticipationRequest.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            3,
            Guid.NewGuid(),
            roles ?? ["selling"],
            deadline ?? Deadline,
            "fingerprint-abc",
            "کمپین نمونه",
            Now.AddDays(3),
            effectiveTo,
            Now);

    [Fact]
    public void Create_freezes_identity_pending_status_and_raises_one_requested_event()
    {
        var campaignId = Guid.NewGuid();
        var sellerId = Guid.NewGuid();
        var request = CampaignParticipationRequest.Create(
            Guid.NewGuid(), campaignId, 5, sellerId, ["Selling"], Deadline, "fp", "C", Now.AddDays(3), Now.AddDays(4), Now);

        Assert.Equal(campaignId, request.CampaignId);
        Assert.Equal(sellerId, request.SellerPartyId);
        Assert.Equal(5, request.CampaignRevision);
        Assert.Equal(CampaignParticipationStatuses.Pending, request.Status);
        Assert.Equal("selling", request.Roles);
        Assert.True(request.IsOpen(Now));
        Assert.Equal(CampaignParticipationStatuses.Pending, request.EffectiveStatus(Now));
        var evt = Assert.Single(request.DomainEvents.OfType<CampaignParticipationRequestedDomainEvent>());
        Assert.Equal(campaignId, evt.CampaignId);
        Assert.Equal(sellerId, evt.SellerPartyId);
    }

    [Fact]
    public void Create_rejects_non_future_deadline_and_empty_roles()
    {
        Assert.Throws<ContractOperationException>(() => NewRequest(deadline: Now));
        Assert.Throws<ContractOperationException>(() => NewRequest(deadline: Now.AddSeconds(-1)));
        Assert.Throws<ContractOperationException>(() => NewRequest(roles: ["  "]));
        Assert.Throws<ContractOperationException>(() => NewRequest(roles: ["a", "b", "c", "d", "e"]));
    }

    [Fact]
    public void Create_rejects_effective_end_before_start_and_blank_fingerprint()
    {
        Assert.Throws<ContractOperationException>(() => NewRequest(effectiveTo: Now.AddSeconds(-1)));
        Assert.Throws<ContractOperationException>(() => CampaignParticipationRequest.Create(
            Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid(), ["selling"], Deadline, "  ", "C", Now, null, Now));
    }

    [Fact]
    public void Accept_and_decline_persist_status_and_response_instant_when_open()
    {
        var accepted = NewRequest();
        accepted.Accept(Now.AddHours(1));
        Assert.Equal(CampaignParticipationStatuses.Accepted, accepted.Status);
        Assert.Equal(Now.AddHours(1), accepted.RespondedAt);
        Assert.False(accepted.IsOpen(Now.AddHours(2)));

        var declined = NewRequest();
        declined.Decline(Now.AddHours(1));
        Assert.Equal(CampaignParticipationStatuses.Declined, declined.Status);
        Assert.Equal(Now.AddHours(1), declined.RespondedAt);
    }

    [Fact]
    public void Responding_at_or_past_the_deadline_is_rejected_as_late()
    {
        var request = NewRequest();
        Assert.Throws<ContractOperationException>(() => request.Accept(Deadline));
        Assert.Throws<ContractOperationException>(() => request.Decline(Deadline.AddSeconds(1)));
        Assert.Equal(CampaignParticipationStatuses.Pending, request.Status);
        Assert.Null(request.RespondedAt);
    }

    [Fact]
    public void Responding_twice_is_rejected_so_a_resolved_request_cannot_flip()
    {
        var request = NewRequest();
        request.Accept(Now.AddHours(1));
        Assert.Throws<ContractOperationException>(() => request.Decline(Now.AddHours(2)));
        Assert.Equal(CampaignParticipationStatuses.Accepted, request.Status);
    }

    [Fact]
    public void Due_but_unanswered_request_reports_expired_effective_status_while_status_stays_pending()
    {
        var request = NewRequest();
        Assert.Equal(CampaignParticipationStatuses.Pending, request.Status);
        Assert.Equal(CampaignParticipationStatuses.Expired, request.EffectiveStatus(Deadline));
        Assert.False(request.IsOpen(Deadline));
    }

    [Fact]
    public void SupersedeIfOpen_invalidates_pending_but_leaves_resolved_history_untouched()
    {
        var pending = NewRequest();
        pending.SupersedeIfOpen(Now.AddHours(1));
        Assert.Equal(CampaignParticipationStatuses.Superseded, pending.Status);
        Assert.Equal(Now.AddHours(1), pending.RespondedAt);

        var accepted = NewRequest();
        accepted.Accept(Now.AddHours(1));
        accepted.SupersedeIfOpen(Now.AddHours(2));
        Assert.Equal(CampaignParticipationStatuses.Accepted, accepted.Status);
    }
    [Fact]
    public void Request_must_have_deadline_before_campaign_start_and_known_role()
    {
        Assert.Throws<ContractOperationException>(() => NewRequest(deadline: Now.AddDays(3)));
        Assert.Throws<ContractOperationException>(() => NewRequest(roles: ["partner"]));
    }

    [Fact]
    public void Material_revision_change_clears_confirmation_and_old_response_authority()
    {
        var campaign = CommercialCampaign.CreateDraft(Guid.NewGuid(), null, "C", Now.AddDays(3), null, Now);
        campaign.Confirm(1, Deadline, "revision-one", Now);
        Assert.True(campaign.IsCurrentParticipation(1, "revision-one"));
        Assert.False(campaign.IsCurrentParticipation(1, "other-terms"));
        campaign.AdvanceRevision(1, Now.AddHours(1));
        Assert.Equal(2L, campaign.Revision);
        Assert.Equal(CampaignStatuses.Draft, campaign.Status);
        Assert.Null(campaign.ConfirmedRevision);
        Assert.Null(campaign.ParticipationDeadline);
        Assert.Null(campaign.ParticipationFingerprint);
        Assert.False(campaign.IsCurrentParticipation(1, "revision-one"));
        Assert.False(campaign.IsConfirmationReplay(1, Deadline, "revision-one"));
        campaign.Confirm(2, Deadline, "revision-two", Now.AddHours(1));
        Assert.True(campaign.IsCurrentParticipation(2, "revision-two"));
        Assert.False(campaign.IsCurrentParticipation(1, "revision-one"));
    }

}
