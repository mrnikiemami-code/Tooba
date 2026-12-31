using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    private sealed record SearchFixture(ShippingFixture First, ShippingFixture Second,
        CampaignSelectedFundingOwnerEvidence FirstFunding, CampaignSelectedFundingOwnerEvidence SecondFunding,
        CampaignSelectedCapacityBinding[] FirstBindings, CampaignSelectedCapacityBinding[] SecondBindings,
        CampaignCompositionCapacitySnapshot Capacity);

    private static SearchFixture SearchStage(BenefitInput? secondBenefit = null, long? secondBudget = null,
        long? secondRemaining = null, bool combinable = true,
        CampaignCompositionObjective objective = CampaignCompositionObjective.MaximizeDirectPayableReduction,
        CampaignCompositionPriority priority = CampaignCompositionPriority.NoPriority, int? maximumStack = null)
    {
        var stage = Stage([Shipping("percentage")], objective: objective, priority: priority, maximumStack: maximumStack);
        stage = stage with { Source = stage.Source with { Candidate = stage.Source.Candidate with
            { CombinableWithCampaigns = combinable } } };
        if (priority == CampaignCompositionPriority.ExplicitOwnerOrder)
        {
            var c1 = stage.Source.Candidate;
            stage = stage with { Source = stage.Source with { Candidate = c1 with
            {
                SelectionOrder = new(c1.Id, c1.CommercialRevision, 1, 1, "TEST-ONLY-FIRST", stage.Basis.Scope,
                    stage.Policy.Identity, At, At.AddHours(1))
            } } };
        }
        var (first, firstProof) = Fund(stage);
        var b = secondBenefit ?? Shipping("percentage");
        // Preserve the cap-to-benefit identity when constructing the distinct second candidate.
        b = b with { BenefitId = Id(810), Caps = b.Caps.Select(cap => cap with { BenefitId = Id(810) }).ToArray() };
        var id = new CampaignCompositionCandidateId(Id(910), Id(911));
        var c = first.Source.Candidate;
        var gates = CampaignExecutionGatePolicy.Evaluate(new(id.CampaignId, id.RevisionId, 1, first.Basis.Scope,
            first.Policy.Identity, At), first.Policy, c.RequiredGates, c.RequiredGates.Select(g => new ShippingStageVerifier(g)).ToArray(),
            StageBudget(), default);
        var secondSource = first.Source with
        {
            Candidate = c with { Id = id, SellerPartyId = OtherSeller, BenefitIds = [b.BenefitId],
                MatchedLineIds = [Id(2)], AuthorizedPaidSellers = [OtherSeller], Gates = gates,
                SelectionOrder = priority == CampaignCompositionPriority.ExplicitOwnerOrder ? new(id, c.CommercialRevision, 2, 1,
                    "TEST-ONLY-SECOND", first.Basis.Scope, first.Policy.Identity, At, At.AddHours(1)) : null },
            Terms = first.Source.Terms with { CampaignId = id.CampaignId, RevisionId = id.RevisionId,
                SellerPartyId = OtherSeller, PromotionId = Id(912), PromotionVersionId = Id(913),
                Document = first.Source.Terms.Document with { Benefits = [b] } }
        };
        var (second, secondProof) = Fund(first with { Source = secondSource }, budgetCap: secondBudget);
        CampaignSelectedCapacityBinding[] Bindings(ShippingFixture f, Guid seller, string prefix, long? cap)
        {
            var campaign = f.Source.Candidate.Id.CampaignId;
            return [Bucket(f, new(CampaignSelectedMovementKind.LifetimeBudget, campaign, "IRR"), prefix + "-budget", cap),
                Bucket(f, new(CampaignSelectedMovementKind.OrderCount, campaign), prefix + "-order", null),
                Bucket(f, new(CampaignSelectedMovementKind.FunderCost, campaign, "IRR", "seller", seller), prefix + "-seller", null)];
        }
        var a = Bindings(first, Seller, "first", null);
        var z = Bindings(second, OtherSeller, "second", secondBudget);
        CampaignCompositionCapacityEntry[] entries = secondBudget.HasValue
            ? [CapacityEntry(z[0], secondRemaining ?? secondBudget.Value)] : [];
        var capacity = CapacitySnapshot(first, entries);
        return new(first, second, firstProof, secondProof, a, z, capacity);
    }

    private static CampaignSelectedCompositionEvaluation SearchRun(SearchFixture f, bool second = true,
        CampaignSelectedCapacityBinding[]? bindings = null, CampaignCompositionCapacitySnapshot? snapshot = null,
        ICampaignCompositionWorkBudget? budget = null, CampaignCompositionAuthorityFacts? authority = null,
        CancellationToken token = default)
    {
        // Deliberately reverse the candidate/evidence order. Projection is by exact candidate id,
        // never positional. Each source references the corresponding complete-set instance.
        CampaignSelectedMerchandiseCampaign[] sources = second ? [f.Second.Source, f.First.Source] : [f.First.Source];
        var candidates = new CampaignCompositionCandidateSet(true, sources.Select(s => s.Candidate).ToArray());
        var owner = CapacityOwner(f.First, bindings ?? (second ? f.SecondBindings.Concat(f.FirstBindings).ToArray() : f.FirstBindings));
        var evidence = new CampaignSelectedCompositionEvidence(f.First.Basis, sources, [], f.First.Evidence, [],
            second ? [f.SecondFunding, f.FirstFunding] : [f.FirstFunding], owner);
        return CampaignCompositionPolicy.EvaluateSelected(candidates, authority ?? f.First.Authority,
            snapshot ?? f.Capacity, f.First.Policy, evidence, budget ?? StageBudget(), token);
    }

    [Fact]
    public void Actual_search_returns_whole_disjoint_shipping_winner_with_exact_same_invocation_receipt()
    {
        var f = SearchStage();
        var result = SearchRun(f);
        Assert.Equal(CampaignCompositionStatus.Evaluated, result.Result.Status);
        var winner = result.Result.Winner!;
        var receipt = result.WinnerReceipt!;
        Assert.Equal(new[] { f.First.Source.Candidate.Id, f.Second.Source.Candidate.Id }, winner.CandidateIds.ToArray());
        Assert.Equal(400000L, winner.DirectReductionMinor);
        Assert.Equal(10400000L, winner.RemainingDirectPayableMinor);
        Assert.Equal(winner.CandidateIds.ToArray(), receipt.CandidateIds.ToArray());
        Assert.Equal(winner.CommitmentFingerprint, receipt.CommitmentFingerprint);
        Assert.Same(winner.AdditionalDemands, receipt.Calculation.AdditionalDemands);
        Assert.Equal(6, receipt.Calculation.Movements.Count);
        Assert.Equal(400000L, receipt.Calculation.Calculation.TotalCostMinor);
        Assert.Equal(2, receipt.Calculation.Calculation.Calculation.ShippingPhase.Shipping.Count);
    }

    [Fact]
    public void Actual_search_projects_potential_zero_rows_without_consuming_them_or_changing_tie_commitment()
    {
        var f = SearchStage(Shipping("free", cap: 0));
        var one = SearchRun(f, second: false);
        var both = SearchRun(f);
        Assert.Equal(CampaignCompositionStatus.Evaluated, both.Result.Status);
        Assert.Equal(one.Result.Winner!.CommitmentFingerprint, both.Result.Winner!.CommitmentFingerprint);
        Assert.Equal(150000L, both.Result.Winner.DirectReductionMinor);
        Assert.Single(both.WinnerReceipt!.CandidateIds);
        Assert.Equal(3, both.WinnerReceipt.Calculation.Movements.Count);
        // Unused evidence may be present, but malformed or aliased potential keys
        // are not silently ignored even for the zero-award candidate.
        var invalid = f.FirstBindings.Concat(f.SecondBindings.Select((b, i) =>
            i == 0 ? b with { BucketKey = f.FirstBindings[0].BucketKey } : b)).ToArray();
        var blocked = SearchRun(f, bindings: invalid);
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, blocked.Result.Status);
        Assert.Null(blocked.WinnerReceipt);
    }

    [Fact]
    public void Actual_search_skips_definite_capacity_exclusion_but_unknown_proof_discards_previous_best()
    {
        var f = SearchStage(secondBudget: 400000, secondRemaining: 249999);
        var rejected = SearchRun(f);
        Assert.Equal(CampaignCompositionStatus.Evaluated, rejected.Result.Status);
        Assert.Equal(f.First.Source.Candidate.Id, Assert.Single(rejected.Result.Winner!.CandidateIds));
        Assert.Equal(150000L, rejected.Result.Winner.DirectReductionMinor);
        // No binding for a positive actual movement: not a proved exclusion.
        var unknown = SearchRun(f, bindings: f.FirstBindings.Concat(f.SecondBindings.Skip(1)).ToArray());
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, unknown.Result.Status);
        Assert.Null(unknown.Result.Winner);
        Assert.Null(unknown.WinnerReceipt);
        // The immutable authored cap also proves infeasibility; it is not unknown.
        var authored = SearchRun(SearchStage(secondBudget: 249999, secondRemaining: 249999));
        Assert.Equal(CampaignCompositionStatus.Evaluated, authored.Result.Status);
        Assert.Equal(150000L, authored.Result.Winner!.DirectReductionMinor);
    }

    [Fact]
    public void Actual_search_different_commitment_equal_payable_and_exhaustion_have_no_receipt()
    {
        var f = SearchStage(Shipping("percentage") with { ShippingPercentageBps = 3000 }, combinable: false);
        var tied = SearchRun(f);
        Assert.Equal(CampaignCompositionStatus.PolicyBlocked, tied.Result.Status);
        Assert.Equal(CampaignCompositionReason.DifferentCommitmentsTie, tied.Result.Reason);
        Assert.Null(tied.WinnerReceipt);
        var exhausted = SearchRun(f, budget: new CampaignRewardWorkBudget(new(1, 1)));
        Assert.Equal(CampaignCompositionStatus.ResourceLimit, exhausted.Result.Status);
        Assert.Null(exhausted.Result.Winner);
        Assert.Null(exhausted.WinnerReceipt);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => SearchRun(f, token: cts.Token));
    }

    [Fact]
    public void Actual_search_full_authority_and_capacity_index_cost_is_paid_once_not_per_alternative()
    {
        var f = SearchStage();
        var extraResources = Enumerable.Range(0, 100).Select(i => new CampaignCompositionResourceAuthority(
            new(CampaignCompositionResourceKind.GrantDimension, Seller, Id(30000 + i), Dimension: CampaignPlanDimension.GiftCost),
            0, 1, "TEST-ONLY-UNUSED", [])).ToArray();
        var extraCapacity = Enumerable.Range(0, 100).Select(i => new CampaignCompositionCapacityEntry(
            new(CampaignCompositionCapacityKind.ClaimBucket, BucketKey: "unused-" + i), 0, 100, 0, 1, "TEST-ONLY")).ToArray();
        var largeAuthority = f.First.Authority with { Resources = f.First.Authority.Resources.Concat(extraResources).ToArray() };
        var largeCapacity = f.Capacity with { Entries = f.Capacity.Entries.Concat(extraCapacity).ToArray() };
        (long Work, long Bytes) Measure(bool second, bool large)
        {
            var w = StageBudget();
            long before = w.RemainingWork, bytes = w.RemainingSnapshotBytes;
            var result = SearchRun(f, second: second, budget: w, authority: large ? largeAuthority : f.First.Authority,
                snapshot: large ? largeCapacity : f.Capacity);
            Assert.Equal(CampaignCompositionStatus.Evaluated, result.Result.Status);
            return (before - w.RemainingWork, bytes - w.RemainingSnapshotBytes);
        }
        var smallOne = Measure(false, false); var largeOne = Measure(false, true);
        var smallBoth = Measure(true, false); var largeBoth = Measure(true, true);
        Assert.Equal(largeOne.Work - smallOne.Work, largeBoth.Work - smallBoth.Work);
        Assert.Equal(largeOne.Bytes - smallOne.Bytes, largeBoth.Bytes - smallBoth.Bytes);
    }

    [Fact]
    public void Actual_search_rejects_parallel_candidate_and_source_identity_instead_of_merging_them()
    {
        var f = SearchStage();
        var set = new CampaignCompositionCandidateSet(true, [f.First.Source.Candidate, f.Second.Source.Candidate]);
        var altered = f.Second.Source with { Candidate = f.Second.Source.Candidate with { MatchedLineIds = [Id(1)] } };
        var evidence = new CampaignSelectedCompositionEvidence(f.First.Basis, [f.First.Source, altered], [],
            f.First.Evidence, [], [f.FirstFunding, f.SecondFunding],
            CapacityOwner(f.First, f.FirstBindings.Concat(f.SecondBindings).ToArray()));
        var drift = CampaignCompositionPolicy.EvaluateSelected(set, f.First.Authority, f.Capacity, f.First.Policy,
            evidence, StageBudget(), default);
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, drift.Result.Status);
        Assert.Null(drift.WinnerReceipt);
        var missing = CampaignCompositionPolicy.EvaluateSelected(set, f.First.Authority, f.Capacity, f.First.Policy,
            evidence with { Sources = [f.First.Source] }, StageBudget(), default);
        Assert.Equal(CampaignCompositionStatus.IncompleteFacts, missing.Result.Status);
        Assert.Null(missing.WinnerReceipt);
    }
}
