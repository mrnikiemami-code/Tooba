using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    [Fact]
    public void Actual_first_policy_selects_first_eligible_not_best_and_binds_nonwinner_order_to_accepted_plan()
    {
        var f = SearchStage(objective: CampaignCompositionObjective.FirstEligibleByApprovedOrder,
            priority: CampaignCompositionPriority.ExplicitOwnerOrder);
        var first = SearchRun(f);
        Assert.Equal(CampaignCompositionReason.FirstEligible, first.Result.Reason);
        Assert.Equal(150000L, first.Result.Winner!.DirectReductionMinor);
        Assert.Equal(f.First.Source.Candidate.Id, Assert.Single(first.WinnerReceipt!.CandidateIds));
        Assert.Equal(250000L, SearchRun(SearchStage(priority: CampaignCompositionPriority.ExplicitOwnerOrder)).Result.Winner!.DirectReductionMinor);
        Assert.Equal(400000L, SearchRun(SearchStage()).Result.Winner!.DirectReductionMinor);

        var (set, e, o) = Acceptance(f);
        var original = CampaignAcceptedPlanPolicy.Evaluate(set, f.First.Authority, f.Capacity, f.First.Policy, e, o, StageBudget(), default);
        Assert.Equal(CampaignAcceptedPlanStatus.Prepared, original.Status);
        Assert.Equal(6, original.Receipt!.LocalFence.Buckets.Count); // all candidates, not merely the first
        var changed = f.Second.Source.Candidate with { SelectionOrder = f.Second.Source.Candidate.SelectionOrder! with { Version = 2 } };
        var changedSet = new CampaignCompositionCandidateSet(true, set.Candidates.Select(c => c.Id == changed.Id ? changed : c).ToArray());
        var changedEvidence = e with { Sources = e.Sources.Select(s => s.Candidate.Id == changed.Id ? s with { Candidate = changed } : s).ToArray() };
        var newOwner = o with { Proofs = o.Proofs.Select(p => p.Kind == CampaignAcceptedProofKind.SelectionOrder
            && p.Key == changed.Id.RevisionId.ToString("N") ? p with { Version = "2" } : p).ToArray() };
        Assert.Null(CampaignAcceptedPlanPolicy.Revalidate(o.Header, original.Receipt.Hashes, changedSet,
            f.First.Authority, f.Capacity, f.First.Policy, changedEvidence, newOwner, StageBudget(), default).Receipt);
        Assert.Null(CampaignAcceptedPlanPolicy.Evaluate(set, f.First.Authority, f.Capacity, f.First.Policy, e,
            o with { Proofs = o.Proofs.Where(p => p.Kind != CampaignAcceptedProofKind.SelectionOrder).ToArray() },
            StageBudget(), default).Receipt);
    }
}
