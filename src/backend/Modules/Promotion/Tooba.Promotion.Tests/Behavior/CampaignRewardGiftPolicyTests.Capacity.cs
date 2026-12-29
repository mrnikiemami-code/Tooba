using Tooba.BuildingBlocks;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardGiftPolicyTests
{
    [Fact]
    public void Selected_gift_capacity_uses_native_offer_supply_and_rejects_mismatched_paid_baseline_or_stock()
    {
        var p = Purchase(50, 1, 60, 100);
        var whole = SelectedBasis(p);
        var policy = GiftStagePolicy(whole);
        var (source, authority, giftEvidence) = GiftStage(whole, policy, p, Gift(Offer(10, 2, 1)));
        var terms = source.Terms;
        source = source with { Terms = terms with { Document = terms.Document with
        {
            Limits = new("unlimited", null, null, null, null, null, "automatic", null, [])
        } } };
        authority = authority with { ShippingSelectionRevision = 5, ShippingSelectionProofReference = "TEST-ONLY-SELECTION" };
        var shipping = new CampaignSelectedShippingOwnerEvidence(whole.Scope, whole.Money.Currency, whole.EvaluatedAt,
            authority.BaselineFingerprint, policy.Identity, 1, authority.ShippingSelectionProofReference!,
            new(whole.CartId, whole.CartVersion, 5, whole.Money.Currency.Code!, true, [],
                NonShippablePaidLineIds: [p.LineId]), new Dictionary<Guid, string>());
        var c = source.Candidate;
        var gate = c.Gates!.Decisions.Single(d => d.GateId == "GATE-BUDGET-FUNDING-RESIDUAL-REFUND").ProofReference!;
        var funding = new CampaignSelectedFundingOwnerEvidence(c.Id, c.CommercialRevision, c.TermsFingerprint,
            source.PayloadHash!, whole.Scope, whole.CartId, whole.CartVersion, whole.EvaluatedAt, whole.Money.Currency,
            authority.BaselineFingerprint, policy.Identity, 1, gate, []);
        CampaignSelectedCapacityBinding Bucket(CampaignSelectedMovementIdentity identity, string key) =>
            new(identity, c.Id, c.CommercialRevision, c.TermsFingerprint, source.PayloadHash!, gate, CampaignCapacityBucketKey.Create(identity)!, 0,
                "unlimited", null, 4, "TEST-ONLY-CAPACITY-" + key);
        var id = c.Id.CampaignId;
        var owner = new CampaignSelectedCapacityOwnerEvidence(true, whole.Scope, whole.CartId, whole.CartVersion,
            whole.EvaluatedAt, whole.Money.Currency, authority.BaselineFingerprint, policy.Identity, 1, null, null,
            [Bucket(new(CampaignSelectedMovementKind.LifetimeBudget, id, "IRR"), "budget"),
                Bucket(new(CampaignSelectedMovementKind.OrderCount, id), "order"),
                Bucket(new(CampaignSelectedMovementKind.FunderCost, id, "IRR", "seller", Seller), "seller")]);
        var supply = new CampaignCompositionCapacityEntry(new(CampaignCompositionCapacityKind.OfferSupply, Seller, Id(1002)),
            0, 100, 0, 6, "TEST-ONLY-STOCK");
        CampaignSelectedCapacityPhaseResult Run(params CampaignCompositionCapacityEntry[] entries) =>
            CampaignSelectedCapacityPhase.Calculate(whole, authority, [source], policy, [giftEvidence], shipping, [], [funding],
                new(true, authority.BaselineFingerprint, whole.Money.Currency, entries), owner, SelectedBudget(), default);
        var result = Run(supply);
        Assert.Equal(CampaignSelectedCapacityPhaseStatus.Prepared, result.Status);
        var preview = result.Preview!;
        Assert.True(preview.HasGrant);
        Assert.Equal(10L, preview.Calculation.TotalCostMinor);
        var demand = Assert.Single(preview.AdditionalDemands);
        Assert.Equal(supply.Key, demand.Key);
        Assert.Equal(2L, demand.Units);
        Assert.Equal(0, demand.Scale);
        Assert.Equal(CampaignSelectedCapacityPhaseReason.SupplyEvidenceUnproved, Run().Reason);
        Assert.Equal(CampaignSelectedCapacityPhaseReason.SupplyEvidenceUnproved, Run(supply with { BaselineDemand = 1 }).Reason);
        Assert.Equal(CampaignSelectedCapacityPhaseReason.SupplyEvidenceUnproved, Run(supply with { AvailableUnits = 1 }).Reason);
        Assert.Equal(CampaignSelectedCapacityPhaseReason.CapacitySnapshotUnproved, Run(supply with { OwnerVersion = null }).Reason);

        CampaignSelectedPlanFenceResult Full(CampaignCompositionCapacityEntry row) =>
            CampaignSelectedPlanFence.Calculate(whole, authority, [source], policy, [giftEvidence], shipping, [], [funding],
                new(true, authority.BaselineFingerprint, whole.Money.Currency, [row]), owner, SelectedBudget(), default);
        var selected = Full(supply);
        Assert.Equal(CampaignSelectedPlanFenceStatus.Prepared, selected.Status);
        var changed = Full(supply with { OwnerVersion = 7 });
        Assert.Equal(CampaignSelectedPlanFenceStatus.Prepared, changed.Status);
        Assert.NotEqual(selected.Receipt!.CommitmentFingerprint, changed.Receipt!.CommitmentFingerprint);
        Assert.Null(Full(supply with { AvailableUnits = 1 }).Receipt);
    }
}
