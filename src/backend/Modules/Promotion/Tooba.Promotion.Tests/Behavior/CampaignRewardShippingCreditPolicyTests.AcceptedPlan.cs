using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    private static (CampaignCompositionCandidateSet Set, CampaignSelectedCompositionEvidence Evidence,
        CampaignAcceptedOwnerEvidence Owner) Acceptance(SearchFixture f)
    {
        var a = f.First.Authority; var s = f.First.Evidence;
        var sources = new[] { f.Second.Source, f.First.Source };
        var bindings = f.SecondBindings.Concat(f.FirstBindings).ToArray();
        var header = new CampaignPlanHeader(a.Scope, new(Id(21000), null, null), a.CartId, a.CartVersion,
            Id(21001), Id(21002), a.Currency.Code, a.Currency.Scale, f.First.Policy.Identity, 3, At, At.AddMinutes(20));
        var proofs = new List<CampaignAcceptedProof>();
        void Add(CampaignAcceptedProofKind kind, string key, string reference = "TEST-ONLY-PROOF", string version = "1")
            => proofs.Add(new(kind, key, reference, version, At, At.AddHours(1)));
        Add(CampaignAcceptedProofKind.Checkout, header.CheckoutId.ToString("N"));
        Add(CampaignAcceptedProofKind.Partition, header.CartId.ToString("N"));
        Add(CampaignAcceptedProofKind.Payment, header.CheckoutId.ToString("N"), "TEST-ONLY-PAYMENT");
        foreach (var group in f.First.Basis.Money.Groups)
            Add(CampaignAcceptedProofKind.Price, group.Key.Price.PriceId.ToString("N"), version: group.Key.Price.OwnerVersion!);
        foreach (var reference in a.Resources.Select(r => r.ProofReference).Distinct(StringComparer.Ordinal))
            Add(CampaignAcceptedProofKind.Resource, reference, reference);
        Add(CampaignAcceptedProofKind.ShippingSelection, header.CartId.ToString("N"), s.SelectionProofReference,
            s.Selection.SelectionRevision.ToString(CultureInfo.InvariantCulture));
        foreach (var group in s.Selection.Groups)
            Add(CampaignAcceptedProofKind.ShippingGroup, group.GroupId.ToString("N"), s.GroupProofReferences[group.GroupId],
                group.Charge!.CaptureRevision.ToString(CultureInfo.InvariantCulture));
        foreach (var b in bindings)
            Add(CampaignAcceptedProofKind.Capacity, "claim:" + b.BucketKey, b.ProofReference, b.OwnerVersion.ToString(CultureInfo.InvariantCulture));
        var funding = new[] { f.SecondFunding, f.FirstFunding };
        foreach (var source in sources)
            if (source.Candidate.SelectionOrder is { } order)
                Add(CampaignAcceptedProofKind.SelectionOrder, source.Candidate.Id.RevisionId.ToString("N"), order.ProofReference,
                    order.Version.ToString(CultureInfo.InvariantCulture));
        foreach (var p in funding)
        {
            Add(CampaignAcceptedProofKind.CandidateSources, p.Id.RevisionId.ToString("N"));
            Add(CampaignAcceptedProofKind.FundingSources, p.Id.RevisionId.ToString("N"), p.FundingProofReference);
        }
        var publications = sources.Select(source =>
        {
            var c = source.Candidate; var t = source.Terms;
            return new CampaignAcceptedPublication(new(c.Id.CampaignId, c.Id.RevisionId, c.CommercialRevision,
                t.PromotionId, t.PromotionVersionId, t.RuleVersion, c.TermsFingerprint, source.PayloadHash!, c.SellerPartyId, 1, 1, false),
                true, true, "TEST-ONLY-PUBLICATION", At, At.AddHours(1), []);
        }).ToArray();
        var reversal = sources.Select(source =>
        {
            var plan = Assert.Single(source.Terms.Document.FundingPlans);
            var allocation = Assert.Single(plan.Allocations);
            var seller = source.Candidate.SellerPartyId!.Value;
            return new CampaignAcceptedReversal(source.Candidate.Id.RevisionId, plan.PlanId, allocation.AllocationId,
                CampaignRewardCostDimension.Shipping, "seller", seller, seller, "TEST-ONLY-REVERSAL", "1", At, At.AddHours(1));
        }).ToArray();
        var evidence = new CampaignSelectedCompositionEvidence(f.First.Basis, sources, [], s, [], funding, CapacityOwner(f.First, bindings));
        var owner = new CampaignAcceptedOwnerEvidence(true, header, a.BaselineFingerprint, At,
            new(a.Scope, header.Policy, 1, "TEST-ONLY-TTL", 1800, At, At.AddHours(1)),
            new(Id(21003), false, "TEST-ONLY-PAYMENT", "1"), null, publications, [], proofs, reversal);
        return (new(true, sources.Select(x => x.Candidate).ToArray()), evidence, owner);
    }

    [Fact]
    public void Shadow_compares_actual_selected_shipping_without_certifying_legacy_funding_or_baseline_drift()
    {
        var f = SearchStage(secondBudget: 400000, secondRemaining: 249999, maximumStack: 1);
        var (set, evidence, owner) = Acceptance(f);
        var initial = CampaignAcceptedPlanPolicy.Evaluate(set, f.First.Authority, f.Capacity,
            f.First.Policy, evidence, owner, StageBudget(), default).Receipt!;
        var receipt = CampaignAcceptedPlanPolicy.Revalidate(owner.Header, initial.Hashes, set, f.First.Authority,
            f.Capacity, f.First.Policy, evidence, owner, StageBudget(), default).Receipt!;
        Assert.True(receipt.Revalidated);
        var shipping = receipt.Winner.Calculation.Calculation.Calculation.ShippingPhase;
        var lines = evidence.Basis.Money.Groups.SelectMany(g => g.Lines.Select(l =>
            new CampaignLegacyShadowLine(l.LineId, g.Key.SellerId, g.Key.Price.PriceId, l.ScaledQuantity,
                l.BaseMinor, 0, l.BaseMinor, [], false))).ToArray();
        var capture = new CampaignLegacyShadowCapture(owner.Header, owner.EvaluatedAt,
            owner.InvocationBaselineFingerprint, evidence.Basis.StableMaterialFingerprint,
            shipping.OriginalShippingMinor, lines);
        PromotionShadowAssessment Compare(CampaignLegacyShadowCapture? old, CampaignAcceptedPlanReceipt? plan = null) =>
            CampaignPromotionShadowPolicy.Compare(old, plan ?? receipt, evidence, owner, StageBudget(), default);

        var actual = Compare(capture);
        Assert.Equal(PromotionShadowStatus.Compared, actual.Status);
        Assert.True(actual.Differences.HasFlag(PromotionShadowDifferences.Decision));
        Assert.True(actual.Differences.HasFlag(PromotionShadowDifferences.Amount));
        Assert.True(actual.Differences.HasFlag(PromotionShadowDifferences.AdditionalRewardDimension));
        Assert.False(actual.Differences.HasFlag(PromotionShadowDifferences.LineAttribution));
        Assert.False(actual.FundingParityProved);
        Assert.Equal(PromotionShadowReason.MissingVerifiedFacts, Compare(null).Reason);
        Assert.Equal(PromotionShadowReason.MissingVerifiedFacts, Compare(capture, initial).Reason);
        Assert.Equal(PromotionShadowReason.BaselineMismatch, Compare(capture with { EvaluatedAt = owner.EvaluatedAt.AddSeconds(1) }).Reason);
        Assert.Equal(PromotionShadowReason.BaselineMismatch, Compare(capture with { PaidMaterialFingerprint = new string('f', 64) }).Reason);
        Assert.Equal(PromotionShadowReason.BaselineMismatch, Compare(capture with { Lines = [] }).Reason);
        Assert.Equal(PromotionShadowReason.BaselineMismatch, Compare(capture with { Lines =
            lines.Select((l, i) => i == 0 ? l with { PriceId = Guid.NewGuid() } : l).ToArray() }).Reason);
        Assert.Equal(PromotionShadowReason.InvalidCapture, Compare(capture with { Lines = [.. lines, lines[0]] }).Reason);
        Assert.True(Compare(capture with { Lines = lines.Select(l => l with { HasRejection = true }).ToArray() })
            .Differences.HasFlag(PromotionShadowDifferences.LegacyRejection));
    }

    [Fact]
    public void Accepted_plan_has_separate_identity_and_rejects_changed_nonwinner_versions_and_settlement_routes()
    {
        var f = SearchStage(secondBudget: 400000, secondRemaining: 249999, maximumStack: 1);
        var (set, e, o) = Acceptance(f);
        CampaignAcceptedPlanResult Evaluate(CampaignAcceptedOwnerEvidence owner, CampaignSelectedCompositionEvidence? evidence = null,
            CampaignCompositionCapacitySnapshot? capacity = null) =>
            CampaignAcceptedPlanPolicy.Evaluate(set, f.First.Authority, capacity ?? f.Capacity, f.First.Policy, evidence ?? e, owner, StageBudget(), default);
        var original = Evaluate(o);
        Assert.Equal(CampaignAcceptedPlanStatus.Prepared, original.Status);
        var receipt = original.Receipt!;
        Assert.Equal(f.First.Source.Candidate.Id, Assert.Single(receipt.Winner.CandidateIds));
        Assert.NotEqual(receipt.Hashes.PlanId, receipt.Hashes.PlanFingerprint);
        Assert.NotEqual(receipt.Winner.CommitmentFingerprint, receipt.Hashes.PlanFingerprint);
        Assert.Equal(6, receipt.LocalFence.Buckets.Count);
        Assert.Equal(2, receipt.LocalFence.Publications.Count);
        Assert.Equal(receipt.Hashes, Evaluate(o with
        {
            Proofs = o.Proofs.Reverse().ToArray(), Publications = o.Publications.Reverse().ToArray(), Reversals = o.Reversals.Reverse().ToArray()
        }).Receipt!.Hashes);

        var changed = o with { Publications = o.Publications.Select(p => p.Revision.RevisionId == f.Second.Source.Candidate.Id.RevisionId
            ? p with { Revision = p.Revision with { Epoch = 2 } } : p).ToArray() };
        var replacement = Evaluate(changed).Receipt!;
        Assert.Equal(receipt.Hashes.PlanId, replacement.Hashes.PlanId);
        Assert.NotEqual(receipt.Hashes.PlanFingerprint, replacement.Hashes.PlanFingerprint);
        Assert.Null(CampaignAcceptedPlanPolicy.Revalidate(o.Header, receipt.Hashes, set, f.First.Authority, f.Capacity,
            f.First.Policy, e, changed, StageBudget(), default).Receipt);
        var changedCapacity = f.Capacity with { Entries = f.Capacity.Entries.Select(x => x with { AvailableUnits = 249998 }).ToArray() };
        Assert.NotEqual(receipt.Hashes.PlanFingerprint, Evaluate(o, capacity: changedCapacity).Receipt!.Hashes.PlanFingerprint);
        Assert.Null(Evaluate(o with { Reversals = o.Reversals.Where(p => p.RevisionId != f.First.Source.Candidate.Id.RevisionId).ToArray() }).Receipt);
        Assert.Null(Evaluate(o with { Ttl = o.Ttl with { MaximumSeconds = 1199 } }).Receipt);
        Assert.Null(Evaluate(o with { Payment = o.Payment with { MethodId = null } }).Receipt);
        Assert.Null(Evaluate(o with { ProtectedCouponReference = Id(21004) }).Receipt);
        Assert.Null(Evaluate(o with { Proofs = o.Proofs.Where(p => p.Kind != CampaignAcceptedProofKind.Partition).ToArray() }).Receipt);
        Assert.Null(Evaluate(o with { Proofs = o.Proofs.Select(p => p.Kind == CampaignAcceptedProofKind.Price
            ? p with { ValidUntil = At.AddMinutes(19) } : p).ToArray() }).Receipt);
        Assert.True(CampaignAcceptedPlanPolicy.MatchesLockedVersions(receipt, receipt.LocalFence, At, StageBudget(), default));
        Assert.False(CampaignAcceptedPlanPolicy.MatchesLockedVersions(receipt, receipt.LocalFence with { Generation = 4 }, At, StageBudget(), default));
        Assert.False(CampaignAcceptedPlanPolicy.MatchesLockedVersions(receipt, receipt.LocalFence with { Buckets =
            receipt.LocalFence.Buckets.Select(b => b.Identity.CampaignId == f.Second.Source.Candidate.Id.CampaignId && b.Identity.Kind == CampaignSelectedMovementKind.OrderCount ? b with { OwnerVersion = 8 } : b).ToArray() }, At, StageBudget(), default));
        Assert.False(CampaignAcceptedPlanPolicy.MatchesLockedVersions(receipt, receipt.LocalFence with
        {
            Buckets = receipt.LocalFence.Buckets.Select((b, i) => i == 0 ? b with { WindowEnd = At.AddHours(1) } : b).ToArray()
        }, At, StageBudget(), default));
        Assert.False(CampaignAcceptedPlanPolicy.MatchesLockedVersions(receipt, receipt.LocalFence, o.Header.AcceptedUntil, StageBudget(), default));
    }

    [Fact]
    public void Owner_release_lock_denies_combination_and_priority_without_deleting_diagnostics()
    {
        var f = SearchStage(); // existing diagnostic policy deliberately permits multiple campaigns
        var (set, evidence, owner) = Acceptance(f);
        Assert.Equal(CampaignAcceptedPlanStatus.PolicyBlocked,
            CampaignAcceptedPlanPolicy.Evaluate(set, f.First.Authority, f.Capacity, f.First.Policy, evidence,
                owner, StageBudget(), default).Status);
        var rules = f.First.Policy.Rules;
        Assert.False(CampaignCompositionSelectionPolicy.AllowsEconomicExecution(rules));
        Assert.True(CampaignCompositionSelectionPolicy.AllowsEconomicExecution(rules with { MaximumStack = 1 }));
        Assert.False(CampaignCompositionSelectionPolicy.AllowsEconomicExecution(rules with
            { MaximumStack = 1, Priority = CampaignCompositionPriority.ExplicitOwnerOrder }));
        Assert.True(CampaignCompositionSelectionPolicy.AllowsEconomicExecution(rules with
            { MaximumStack = 1, Objective = CampaignCompositionObjective.FirstEligibleByApprovedOrder,
              Priority = CampaignCompositionPriority.ExplicitOwnerOrder }));
        Assert.False(CampaignCompositionSelectionPolicy.AllowsEconomicExecution(rules with
            { MaximumStack = 2, Objective = CampaignCompositionObjective.FirstEligibleByApprovedOrder,
              Priority = CampaignCompositionPriority.ExplicitOwnerOrder }));
    }

    [Fact]
    public void Accepted_plan_revalidates_same_fixed_window_despite_new_invocation_time_and_baseline()
    {
        var f = SearchStage(maximumStack: 1);
        var (set, e, owner) = Acceptance(f);
        var first = CampaignAcceptedPlanPolicy.Evaluate(set, f.First.Authority, f.Capacity, f.First.Policy, e, owner, StageBudget(), default).Receipt!;
        var at = At.AddMinutes(1); var baseline = new string('e', 64);
        var basis = CampaignSelectedMerchandiseBasisCompiler.Prepare(f.First.Basis.Scope, f.First.Basis.CartId, f.First.Basis.CartVersion,
            at, "IRR", 0, QuantityRoundingMode.Nearest, [StagePurchase(2, OtherSeller), StagePurchase(1, Seller)], StageBudget(), default).Basis!;
        var authority = f.First.Authority with { EvaluatedAt = at, BaselineFingerprint = baseline };
        var fresh = e with { Basis = basis, Shipping = e.Shipping with { EvaluatedAt = at, BaselineFingerprint = baseline },
            Funding = e.Funding.Select(x => x with { EvaluatedAt = at, BaselineFingerprint = baseline }).ToArray(),
            CapacityOwner = e.CapacityOwner with { EvaluatedAt = at, BaselineFingerprint = baseline } };
        var capacity = f.Capacity with { BaselineFingerprint = baseline };
        var result = CampaignAcceptedPlanPolicy.Revalidate(owner.Header, first.Hashes, set, authority, capacity, f.First.Policy,
            fresh, owner with { EvaluatedAt = at, InvocationBaselineFingerprint = baseline }, StageBudget(), default);
        Assert.Equal(CampaignAcceptedPlanStatus.Prepared, result.Status);
        Assert.Equal(first.Hashes, result.Receipt!.Hashes);
        Assert.NotEqual(first.Winner.InvocationBaselineFingerprint, result.Receipt.Winner.InvocationBaselineFingerprint);
        Assert.Equal(CampaignAcceptedPlanStatus.ResourceLimit,
            CampaignAcceptedPlanPolicy.Evaluate(set, f.First.Authority, f.Capacity, f.First.Policy, e, owner,
                new CampaignRewardWorkBudget(new(1, 1)), default).Status);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => CampaignAcceptedPlanPolicy.Evaluate(set, f.First.Authority,
            f.Capacity, f.First.Policy, e, owner, StageBudget(), cts.Token));
    }
}
