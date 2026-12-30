using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    [Fact]
    public void AcceptedS13PartitionVersionBindsNegativeDecisionsAndStableSourceVersions()
    {
        var fixture = SearchStage(maximumStack: 1);
        var basis = fixture.First.Basis;
        var first = new CampaignCartEligibilityDecision("IRR", Id(9001), Id(9002), 1,
            null, null, null, new string('a', 64), false, "NOT_ELIGIBLE", [], [], [],
            [new(Id(9003), "owner", "ref", "1")]);
        var second = first with { CampaignId = Id(9004), RevisionId = Id(9005) };
        var partition = new CampaignCompositionPartitionInput("IRR", 0, [], [], [],
            [first.RevisionId, second.RevisionId], [],
            new(CampaignSelectedMerchandiseStatus.Prepared, basis));
        var projection = new CampaignCompositionBatchProjection(basis.CartId, basis.CartVersion,
            basis.EvaluatedAt, basis.Scope, [partition]);
        var preview = new CampaignCartEligibilityPreview(basis.CartId, basis.CartVersion,
            basis.EvaluatedAt, basis.Scope.Market, "web", [first, second]);
        string? Version(CampaignCartEligibilityDecision[] rows, CampaignCompositionPartitionInput p)
        {
            var batch = new CampaignRewardBatchPreparation(preview,
                rows.Select(x => new CampaignRewardCandidatePreparation(x, "NOT_ELIGIBLE", null, null)).ToArray());
            return CampaignAcceptedPlanFactsReader.CaptureVersion(batch, projection, p,
                new CampaignRewardWorkBudget(new(10000, 1024 * 1024)), default);
        }
        var original = Assert.IsType<string>(Version([first, second], partition));
        Assert.Equal(original, Version([second, first], partition));
        Assert.NotEqual(original, Version([first, second with { SourceVersions = [new(Id(9003), "owner", "ref", "2")] }], partition));
        Assert.Null(Version([first], partition));
        Assert.Null(Version([first, second], partition with { NegativeRevisionIds = [first.RevisionId, first.RevisionId] }));
        Assert.Null(Version([first, second with { Eligible = null }], partition));
    }
}
