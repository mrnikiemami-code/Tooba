using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardGiftPolicyTests
{
    [Fact]
    public void V06_gift_is_outside_order_cap_and_full_replay_funds_identical_protected_gift()
    {
        var p = Purchase(50, 1, 60, 100);
        var whole = SelectedBasis(p);
        var policy = GiftStagePolicy(whole, directCap: true);
        var (source, authority, gifts) = GiftStage(whole, policy, p, Gift(Offer(10, 2, 1)));
        var benefit = Matrix([], "") with { BenefitId = Id(401), Family = "shipping_discount", SetPriceVariant = null,
            SetPriceScopeMode = null, SetPriceScopeBinding = null, ShippingDiscountKind = "percentage",
            ShippingMethodScope = "all_authorized", ShippingPercentageBps = 8000 };
        source = source with
        {
            Candidate = source.Candidate with { BenefitIds = [source.Candidate.BenefitIds[0], benefit.BenefitId] },
            Terms = source.Terms with { Document = source.Terms.Document with
            {
                Benefits = [source.Terms.Document.Benefits[0], benefit],
                Limits = new("unlimited", null, null, null, null, 30, "automatic", null, [])
            } }
        };
        var groupId = Id(9100);
        var charge = new CampaignRewardShippingCharge(whole.CartId, whole.CartVersion, 5, groupId, Seller, "post",
            "IRR", 0, Seller, "seller", "TEST-CAPTURE", 1, "TEST-QUOTE", At.AddHours(-1), At.AddHours(1), 100);
        const string selectionRef = "TEST-ONLY-SELECTION";
        const string groupRef = "TEST-ONLY-SHIPMENT";
        authority = authority with
        {
            OriginalDirectPayableMinor = 6100, ShippingSelectionRevision = 5, ShippingSelectionProofReference = selectionRef,
            Resources = authority.Resources.Concat([new CampaignCompositionResourceAuthority(
                new(CampaignCompositionResourceKind.ShipmentGroup, Seller, groupId), 0, 1, groupRef, [p.LineId])]).ToArray()
        };
        var shipping = new CampaignSelectedShippingOwnerEvidence(whole.Scope, whole.Money.Currency, whole.EvaluatedAt,
            authority.BaselineFingerprint, policy.Identity, 1, selectionRef,
            new(whole.CartId, whole.CartVersion, 5, "IRR", true, [new(groupId, Seller, "post", [p.LineId], charge)], []),
            new Dictionary<Guid, string> { [groupId] = groupRef });
        var c = source.Candidate;
        var gate = c.Gates!.Decisions.Single(d => d.GateId == "GATE-BUDGET-FUNDING-RESIDUAL-REFUND").ProofReference!;
        var funding = new CampaignSelectedFundingOwnerEvidence(c.Id, c.CommercialRevision, c.TermsFingerprint,
            source.PayloadHash!, whole.Scope, whole.CartId, whole.CartVersion, whole.EvaluatedAt, whole.Money.Currency,
            authority.BaselineFingerprint, policy.Identity, 1, gate, []);

        // Real first pass and real accepted replay. Gift costs 10 even though the monetary cap is 30.
        var first = CampaignSelectedShippingPhase.CalculateForDeferredPhase(whole, authority, [source], policy, [gifts], shipping,
            SelectedBudget(), default, out var execution);
        Assert.Equal(CampaignSelectedShippingPhaseStatus.Prepared, first.Status);
        Assert.NotNull(execution);
        var result = CampaignSelectedCostPhase.Calculate(whole, authority, [source], policy, [gifts], shipping, [], [funding],
            SelectedBudget(), default);
        Assert.Equal(CampaignSelectedCostPhaseStatus.Prepared, result.Status);
        var p2 = result.Preview!;
        Assert.Equal(40L, p2.TotalCostMinor);
        Assert.Equal(6070L, p2.Calculation.ShippingPhase.RemainingDirectPayableMinor);
        var cap = Assert.Single(p2.Calculation.OrderCaps);
        Assert.Equal(80L, cap.RequestedMinor);
        Assert.Equal(30L, cap.AwardedMinor);
        Assert.True(cap.DirectRecalculated);
        var gift = Assert.Single(p2.Calculation.ShippingPhase.GiftPhase.Gifts);
        Assert.Equal(10L, gift.Recalculation.Calculation.ProposedCostMinor);
        Assert.Equal(2m, Assert.Single(gift.Recalculation.Calculation.Rows).ProposedQuantity);
        Assert.Equal(60L, Assert.Single(gift.PaidSlices).QuantityScaled);
        Assert.Equal(40L, Assert.Single(p2.Campaigns).Benefits.SelectMany(b => b.Funding.Shares).Sum(s => s.Minor));

        // The replay fence compares actual gift identity and quantity, not merely aggregate cost.
        var firstPreview = first.Preview!;
        var replay = new CampaignSelectedOrderCapReplay();
        Assert.True(replay.Record(c.Id, new(CampaignRewardOrderCapStatus.RequiresRecalculation, "TEST", 30, 80,
            [new(benefit.BenefitId, CampaignRewardCostDimension.Shipping, 80, 30)]), true,
            new HashSet<Guid> { benefit.BenefitId }, [], firstPreview.Shipping, SelectedBudget()));
        Assert.True(replay.FenceProtected(firstPreview, execution!, [gifts], SelectedBudget(), default));
        Assert.True(replay.Begin(1));
        Assert.True(replay.FenceProtected(firstPreview, execution!, [gifts], SelectedBudget(), default));
        var original = Assert.Single(firstPreview.GiftPhase.Gifts);
        var calc = original.Recalculation.Calculation;
        var sameCostDifferentQuantity = original with { Recalculation = original.Recalculation with
        {
            Calculation = calc with { Rows = [Assert.Single(calc.Rows) with { ProposedQuantity = 1 }] }
        } };
        var changed = firstPreview with { GiftPhase = firstPreview.GiftPhase with { Gifts = [sameCostDifferentQuantity] } };
        Assert.False(replay.FenceProtected(changed, execution!, [gifts], SelectedBudget(), default));
    }
}
