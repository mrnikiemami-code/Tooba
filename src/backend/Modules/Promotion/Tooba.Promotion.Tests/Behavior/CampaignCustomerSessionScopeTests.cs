using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCustomerSessionScopeTests
{
    [Fact]
    public void Legacy_or_changed_market_and_caller_cannot_resume_bound_session()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var campaign = CommercialCampaign.CreateDraft(Guid.NewGuid(), seller, "Test", now, null, now);
        var scope = new CampaignCustomerEditScope(new PromotionCampaignScope(campaign.CampaignId, seller), actor);
        var grant = new CampaignCustomerDirectoryGrant(actor, campaign.CampaignId, seller, "IR");
        var fingerprint = CampaignCustomerSessionScopePolicy.Fingerprint(scope, grant);
        var session = CampaignCustomerEditSession.Create(Guid.NewGuid(), actor, campaign, "include", Guid.NewGuid(), null, now);
        Assert.Throws<ContractOperationException>(() => session.RequireDirectoryScope(fingerprint));
        session.BindDirectoryScope(fingerprint);
        session.RequireDirectoryScope(fingerprint);
        Assert.Throws<ContractOperationException>(() => session.BindDirectoryScope(fingerprint));
        Assert.Throws<ContractOperationException>(() => session.RequireDirectoryScope(
            CampaignCustomerSessionScopePolicy.Fingerprint(scope, grant with { Market = "TR" })));
        var admin = scope with { Campaign = scope.Campaign with { CallerSellerId = null } };
        Assert.Throws<ContractOperationException>(() => session.RequireDirectoryScope(
            CampaignCustomerSessionScopePolicy.Fingerprint(admin, grant)));
    }
}
