using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    private static CampaignSelectedPlanFenceResult PlanFence(ShippingFixture f, CampaignSelectedFundingOwnerEvidence proof,
        CampaignSelectedCapacityOwnerEvidence? owner, CampaignCompositionCapacitySnapshot? capacity,
        ICampaignCompositionWorkBudget? work = null, CancellationToken token = default) =>
        CampaignSelectedPlanFence.Calculate(f.Basis, f.Authority, [f.Source], f.Policy, [], f.Evidence,
            [], [proof], capacity, owner, work ?? StageBudget(), token);

    [Fact]
    public void Selected_commitment_is_clock_independent_but_invocation_binding_is_not()
    {
        var (f, proof) = Fund(Stage([Shipping("percentage")]));
        var id = f.Source.Candidate.Id.CampaignId;
        var budget = Bucket(f, new(CampaignSelectedMovementKind.LifetimeBudget, id, "IRR"), "budget", null);
        var order = Bucket(f, new(CampaignSelectedMovementKind.OrderCount, id), "order", null);
        var funder = Bucket(f, new(CampaignSelectedMovementKind.FunderCost, id, "IRR", "seller", Seller), "seller", null);
        var owner = CapacityOwner(f, [budget, order, funder]);
        var snapshot = CapacitySnapshot(f);
        var first = PlanFence(f, proof, owner, snapshot);
        Assert.Equal(CampaignSelectedPlanFenceStatus.Prepared, first.Status);
        var original = first.Receipt!;
        Assert.True(original.HasGrant);
        Assert.Equal(10650000L, original.RemainingDirectPayableMinor);
        Assert.True(CampaignCanonicalWriter.IsFingerprint(original.CommitmentFingerprint));
        Assert.True(CampaignCanonicalWriter.IsFingerprint(original.SelectedEvidenceFingerprint));
        Assert.NotEqual(original.CommitmentFingerprint, original.SelectedEvidenceFingerprint);

        // New owner read of identical stable material within the same validity window.
        var at = At.AddMinutes(1);
        var basis = CampaignSelectedMerchandiseBasisCompiler.Prepare(f.Basis.Scope, f.Basis.CartId, f.Basis.CartVersion,
            at, "IRR", 0, QuantityRoundingMode.Nearest, [StagePurchase(2, OtherSeller), StagePurchase(1, Seller)],
            StageBudget(), default).Basis!;
        Assert.NotEqual(f.Basis.MerchandiseFingerprint, basis.MerchandiseFingerprint);
        Assert.Equal(f.Basis.StableMaterialFingerprint, basis.StableMaterialFingerprint);
        var baseline = new string('e', 64);
        var later = f with { Basis = basis, Authority = f.Authority with { EvaluatedAt = at, BaselineFingerprint = baseline },
            Evidence = f.Evidence with { EvaluatedAt = at, BaselineFingerprint = baseline } };
        var replay = PlanFence(later, proof with { EvaluatedAt = at, BaselineFingerprint = baseline },
            owner with { EvaluatedAt = at, BaselineFingerprint = baseline, Bindings = [funder, order, budget] },
            snapshot with { BaselineFingerprint = baseline });
        Assert.Equal(CampaignSelectedPlanFenceStatus.Prepared, replay.Status);
        Assert.Equal(original.CommitmentFingerprint, replay.Receipt!.CommitmentFingerprint);
        Assert.Equal(original.SelectedEvidenceFingerprint, replay.Receipt.SelectedEvidenceFingerprint);
        Assert.NotEqual(original.InvocationBaselineFingerprint, replay.Receipt.InvocationBaselineFingerprint);

        var changed = PlanFence(f, proof, owner with { Bindings = [budget with { OwnerVersion = 8 }, order, funder] }, snapshot);
        Assert.Equal(CampaignSelectedPlanFenceStatus.Prepared, changed.Status);
        Assert.NotEqual(original.CommitmentFingerprint, changed.Receipt!.CommitmentFingerprint);
        Assert.Null(PlanFence(f, proof, owner with { Bindings = [budget, order] }, snapshot).Receipt);
        Assert.Null(PlanFence(f, proof, owner, snapshot with { Complete = false }).Receipt);
        Assert.Equal(CampaignSelectedPlanFenceStatus.ResourceLimit,
            PlanFence(f, proof, owner, snapshot, new CampaignRewardWorkBudget(new(1, 1))).Status);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => PlanFence(f, proof, owner, snapshot, token: cancelled.Token));
    }

    [Fact]
    public void Selected_commitment_binds_actual_shipping_quote_and_authored_funding_identity()
    {
        var (f, proof) = Fund(Stage([Shipping("percentage")]));
        var id = f.Source.Candidate.Id.CampaignId;
        var budget = Bucket(f, new(CampaignSelectedMovementKind.LifetimeBudget, id, "IRR"), "budget", null);
        var order = Bucket(f, new(CampaignSelectedMovementKind.OrderCount, id), "order", null);
        var funder = Bucket(f, new(CampaignSelectedMovementKind.FunderCost, id, "IRR", "seller", Seller), "seller", null);
        var owner = CapacityOwner(f, [budget, order, funder]);
        var snapshot = CapacitySnapshot(f);
        var original = PlanFence(f, proof, owner, snapshot).Receipt!;
        var selection = f.Evidence.Selection;
        var group = selection.Groups[0];
        var changedQuote = f with { Evidence = f.Evidence with { Selection = selection with
            { Groups = [group with { Charge = group.Charge! with { QuoteId = "TEST-OTHER-QUOTE" } }, selection.Groups[1]] } } };
        var q = PlanFence(changedQuote, proof, owner, snapshot);
        Assert.Equal(CampaignSelectedPlanFenceStatus.Prepared, q.Status);
        Assert.Equal(original.RemainingDirectPayableMinor, q.Receipt!.RemainingDirectPayableMinor);
        Assert.NotEqual(original.CommitmentFingerprint, q.Receipt.CommitmentFingerprint);
        var terms = f.Source.Terms;
        var plan = Assert.Single(terms.Document.FundingPlans);
        var changedPlan = f with { Source = f.Source with { Terms = terms with { Document = terms.Document with
            { FundingPlans = [plan with { Allocations = [plan.Allocations[0] with { AllocationId = Id(19999) }] }] } } } };
        var funding = PlanFence(changedPlan, proof, owner, snapshot);
        Assert.Equal(CampaignSelectedPlanFenceStatus.Prepared, funding.Status);
        Assert.Equal(original.RemainingDirectPayableMinor, funding.Receipt!.RemainingDirectPayableMinor);
        Assert.NotEqual(original.CommitmentFingerprint, funding.Receipt.CommitmentFingerprint);
    }

    [Fact]
    public void Selected_no_award_has_no_movement_or_fabricated_accepted_plan()
    {
        var (f, proof) = Fund(Stage([Shipping("free", cap: 0)]));
        var result = PlanFence(f, proof, CapacityOwner(f, []), CapacitySnapshot(f));
        Assert.Equal(CampaignSelectedPlanFenceStatus.Prepared, result.Status);
        Assert.False(result.Receipt!.HasGrant);
        Assert.Empty(result.Receipt.Calculation.Movements);
        Assert.Equal(f.Authority.OriginalDirectPayableMinor, result.Receipt.RemainingDirectPayableMinor);
        var payload = new string('f', 64);
        var changed = f with { Source = f.Source with { PayloadHash = payload } };
        var replay = PlanFence(changed, proof with { PayloadHash = payload }, CapacityOwner(changed, []), CapacitySnapshot(changed));
        Assert.Equal(CampaignSelectedPlanFenceStatus.Prepared, replay.Status);
        Assert.Equal(result.Receipt.CommitmentFingerprint, replay.Receipt!.CommitmentFingerprint);
        Assert.NotEqual(result.Receipt.SelectedEvidenceFingerprint, replay.Receipt.SelectedEvidenceFingerprint);
    }

    [Fact]
    public void Selected_fence_reuses_exact_capacity_index_without_per_alternative_full_snapshot_work()
    {
        var (f, proof) = Fund(Stage([Shipping("percentage")]));
        var id = f.Source.Candidate.Id.CampaignId;
        var budget = Bucket(f, new(CampaignSelectedMovementKind.LifetimeBudget, id, "IRR"), "budget", null);
        var order = Bucket(f, new(CampaignSelectedMovementKind.OrderCount, id), "order", null);
        var funder = Bucket(f, new(CampaignSelectedMovementKind.FunderCost, id, "IRR", "seller", Seller), "seller", null);
        var owner = CapacityOwner(f, [budget, order, funder]);
        var large = Enumerable.Range(0, 1000).Select(i => new CampaignCompositionCapacityEntry(
            new(CampaignCompositionCapacityKind.ClaimBucket, BucketKey: "other-" + i), 0, 100, 0, 1, "TEST-ONLY")).ToArray();

        (long Work, long Bytes, string Digest) Measure(CampaignCompositionCapacityEntry[] rows)
        {
            var work = StageBudget();
            var index = CampaignCompositionCapacityPolicy.Freeze(CapacitySnapshot(f, rows), f.Authority, work, default)!;
            long before = work.RemainingWork, bytes = work.RemainingSnapshotBytes;
            var result = CampaignSelectedPlanFence.Calculate(f.Basis, f.Authority, [f.Source], f.Policy, [], f.Evidence,
                [], [proof], index.Snapshot, owner, work, default, index);
            Assert.Equal(CampaignSelectedPlanFenceStatus.Prepared, result.Status);
            var measurement = (before - work.RemainingWork, bytes - work.RemainingSnapshotBytes, result.Receipt!.CommitmentFingerprint);
            var clone = index.Snapshot with { Entries = [] };
            // Passing a different snapshot plus the old index must not silently price against stale rows.
            Assert.Null(CampaignSelectedPlanFence.Calculate(f.Basis, f.Authority, [f.Source], f.Policy, [], f.Evidence,
                [], [proof], clone, owner, work, default, index).Receipt);
            return measurement;
        }
        Assert.Equal(Measure([]), Measure(large)); // same charged work AND bytes per alternative
    }
}
