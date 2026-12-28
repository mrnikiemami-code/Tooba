using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

// S13-14 diagnostics, not S11 publish/activation rules or S14 admission.
// Keep owner gates canonical; existing family-specific proof gates remain additive.
internal static class CampaignRewardExecutionGatePolicy
{
    internal static IReadOnlyList<string> FromTerms(CampaignRewardSnapshotTerms terms, bool marketplace)
    {
        var gates = new SortedSet<string>(CampaignContractRules.ActivationBlockers(terms.Document), StringComparer.Ordinal)
        {
            // Even one independent proposal is not an accepted selected plan,
            // an economic reservation, a tax calculation or a return allocation.
            "GATE-COMPOSITION-CONFLICT",
            "GATE-BUDGET-FUNDING-RESIDUAL-REFUND",
            "GATE-TAX-ORDERING",
            "GATE-REFUND-ALLOCATION"
        };
        if (marketplace && terms.SellerPartyId is null)
            gates.Add("GATE-PARTICIPATION-LIFECYCLE-EDGES");

        // Code text is intentionally absent from the immutable reward document.
        if (terms.HasCoupon || gates.Contains("GATE-COUPON-CODE-POLICY"))
        {
            gates.Add("GATE-COUPON-CODE-POLICY");
            gates.Add("GATE-COUPON-ORDERING-EXCLUSIVITY");
        }
        if (terms.Document.Benefits.Any(b => b.Form == CampaignContractRules.Tiered && b.TierMode == "marginal"))
            gates.Add("GATE-MARGINAL-TIER");
        if (terms.Document.Benefits.Any(b => b.Family == "set_price"
            && b.SetPriceTargets.Any(t => t.TargetKind == "bundle")))
            gates.Add("GATE-BUNDLE-CATALOG-CONTRACT");
        if (terms.Gifts.Count > 0) gates.Add("GATE-GIFT-SUPPLY-VALUATION-CONTRACT");
        if (terms.Document.Benefits.Any(CampaignRewardGiftPolicy.SupportsChoice))
            gates.Add("GATE-GIFT-CHOICE-SCOPE"); // Existing S13 proof diagnostic, not a new S11 gate.
        if (terms.Document.Limits?.FunderLimits.Any(f => f.FunderKind == "partner") == true)
            gates.Add("GATE-PARTNER-MASTER-REGISTRY");
        return Array.AsReadOnly(gates.ToArray());
    }

    // Only called after the existing exact proposal/owner/cart/revision fences.
    // Never move an execution boundary to UnresolvedGates: independent math and
    // a proved zero remain valid diagnostics even while all economic gates are closed.
    internal static CampaignRewardCandidateFacts WithVerifiedProposals(CampaignRewardCandidateFacts facts,
        CampaignRewardCostSources proposals, CampaignRewardLimitProposal limits,
        IReadOnlyList<CampaignRewardCostProposal> costs)
    {
        var gates = new SortedSet<string>(facts.ExecutionGates ?? [], StringComparer.Ordinal);
        gates.UnionWith(proposals.Goods.SelectMany(p => p.ExecutionGates));
        gates.UnionWith(proposals.Tiers.SelectMany(p => p.ExecutionGates));
        gates.UnionWith(proposals.SetPrices.SelectMany(p => p.ExecutionGates));
        gates.UnionWith(proposals.EconomicBundles.SelectMany(p => p.ExecutionGates));
        gates.UnionWith(proposals.Gifts.SelectMany(p => p.ExecutionGates));
        gates.UnionWith(proposals.Choices.SelectMany(p => p.ExecutionGates));
        gates.UnionWith(proposals.Shipping.SelectMany(p => p.ExecutionGates));
        gates.UnionWith(proposals.Credit.SelectMany(p => p.ExecutionGates));
        gates.UnionWith(proposals.Loyalty.SelectMany(p => p.ExecutionGates));
        gates.UnionWith(limits.ExecutionGates);
        gates.UnionWith(costs.SelectMany(p => p.Funding.ExecutionGates));
        return facts with { ExecutionGates = Array.AsReadOnly(gates.ToArray()) };
    }
}
