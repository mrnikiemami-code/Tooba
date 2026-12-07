using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CommercialCampaignAuthoringTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    [Fact]
    public void Multiple_rules_inherit_actual_owner_and_window_but_have_independent_ids_and_versions()
    {
        var owner = Guid.NewGuid();
        var campaign = CommercialCampaign.CreateDraft(Guid.NewGuid(), owner, "  Campaign  ", Now, Now.AddDays(1), Now);
        var a = campaign.CreateRuleDraft(Guid.NewGuid(), "A", Now);
        var b = campaign.CreateRuleDraft(Guid.NewGuid(), "B", Now);
        Assert.Equal("Campaign", campaign.Name);
        Assert.NotEqual(a.PromotionId, b.PromotionId);
        foreach (var rule in new[] { a, b })
        {
            Assert.Equal(campaign.CampaignId, rule.CampaignId);
            Assert.Equal(owner, rule.SellerPartyId);
            Assert.Equal(campaign.EffectiveFrom, rule.EffectiveFrom);
            Assert.Equal(campaign.EffectiveTo, rule.EffectiveTo);
            Assert.False(rule.IsEffectiveAt(Now));
            Assert.Throws<ContractOperationException>(() => rule.Activate(Now));
        }
        var av = PromotionVersion.CreateDraft(Guid.NewGuid(), a.PromotionId, 1, Now);
        var bv = PromotionVersion.CreateDraft(Guid.NewGuid(), b.PromotionId, 1, Now);
        av.AdvanceRevision(1, Now);
        Assert.Equal(1L, bv.Revision);
        Assert.NotEqual(av.PromotionVersionId, bv.PromotionVersionId);
        var standalone = PromotionDefinition.CreateComposableDraft(Guid.NewGuid(), "Standalone", null, Now, null, Now);
        Assert.Null(standalone.CampaignId);
    }

    [Fact]
    public void Creation_replay_checks_immutable_payload_and_exact_owner_even_after_revision_advances()
    {
        var owner = Guid.NewGuid();
        var campaign = CommercialCampaign.CreateDraft(Guid.NewGuid(), owner, "Campaign", Now, Now.AddDays(1), Now);
        campaign.AdvanceRevision(1, Now);
        campaign.RequireCreationReplay(owner, " Campaign ", Now.ToOffset(TimeSpan.FromHours(3)), Now.AddDays(1));
        Assert.Equal(2L, campaign.Revision);
        Assert.Equal(PromotionErrorCodes.Missing, Assert.Throws<ContractOperationException>(() =>
            campaign.RequireCreationReplay(null, "Campaign", Now, Now.AddDays(1))).Code);
        Assert.Equal(PromotionErrorCodes.Missing, Assert.Throws<ContractOperationException>(() =>
            campaign.RequireCreationReplay(Guid.NewGuid(), "Campaign", Now, Now.AddDays(1))).Code);
        Assert.Equal(PromotionErrorCodes.AuthoringRevisionConflict, Assert.Throws<ContractOperationException>(() =>
            campaign.RequireCreationReplay(owner, "Changed", Now, Now.AddDays(1))).Code);
        Assert.Equal(PromotionErrorCodes.AuthoringRevisionConflict, Assert.Throws<ContractOperationException>(() =>
            campaign.RequireCreationReplay(owner, "Campaign", Now, null)).Code);
    }

    [Fact]
    public void Invalid_campaign_owner_window_and_stale_revision_are_rejected()
    {
        Assert.Throws<ContractOperationException>(() =>
            CommercialCampaign.CreateDraft(Guid.NewGuid(), Guid.Empty, "Campaign", Now, null, Now));
        Assert.Throws<ContractOperationException>(() =>
            CommercialCampaign.CreateDraft(Guid.NewGuid(), null, "Campaign", Now, Now, Now));
        var campaign = CommercialCampaign.CreateDraft(Guid.NewGuid(), null, "Campaign", Now, null, Now);
        campaign.AdvanceRevision(1, Now);
        Assert.Equal(PromotionErrorCodes.AuthoringRevisionConflict,
            Assert.Throws<ContractOperationException>(() => campaign.AdvanceRevision(1, Now)).Code);
        Assert.Equal(2L, campaign.Revision);
        Assert.Null(campaign.CreateRuleDraft(Guid.NewGuid(), "Platform", Now).SellerPartyId);
    }
}
