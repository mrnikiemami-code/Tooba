using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Final verified S12 scope for limit metadata and independent cost/funding
/// diagnostics. The preview path has no final shipping charge or selected-net plan.</summary>
internal static class CampaignRewardCostPreviewFence
{
    internal static bool Matches(Guid cartId, int cartVersion, CampaignCartEligibilityDecision final,
        CampaignRewardSnapshotTerms terms, CampaignRewardLimitProposal limits, IReadOnlyList<CampaignRewardCostProposal> costs,
        bool marketplace, CampaignRewardCandidateFacts facts,
        IReadOnlyList<CampaignRewardGiftProposal> gifts, IReadOnlyList<CampaignRewardGiftChoiceProposal> choices)
    {
        if (final.Eligible != true || final.CampaignId != terms.CampaignId || final.RevisionId != terms.RevisionId
            || final.TermsFingerprint != terms.TermsFingerprint || final.Currency != terms.Document.Currency) return false;
        var stamp = new CampaignRewardScopeStamp(cartId, cartVersion, final.CampaignId, final.RevisionId,
            final.TermsFingerprint, final.Currency, terms.CurrencyScale, final.LineIds);
        if (!CampaignRewardDeferredBasisPolicy.MatchesScope(limits.Scope, stamp)
            || !limits.ExecutionGates.Contains("GATE-BUDGET-FUNDING-RESIDUAL-REFUND")) return false;
        var expectedLimits = CampaignRewardLimitPolicy.Prepare(terms, stamp);
        if (limits.Status != expectedLimits.Status || limits.Reason != expectedLimits.Reason
            || !SameLimits(limits.Limits, expectedLimits.Limits)) return false;
        var benefits = terms.Document.Benefits.ToLookup(b => b.BenefitId);
        if (costs.Count != terms.Document.Benefits.Count || costs.Select(c => c.BenefitId).Distinct().Count() != costs.Count
            || final.Purchases.Select(p => p.LineId).Distinct().Count() != final.Purchases.Count) return false;
        var paid = final.Purchases.ToDictionary(p => p.LineId);
        var matched = final.LineIds.ToHashSet();
        if (matched.Count != final.LineIds.Count) return false;
        foreach (var cost in costs)
        {
            if (benefits[cost.BenefitId].Count() != 1 || !CampaignRewardDeferredBasisPolicy.MatchesScope(cost.Scope, stamp)
                || !Enum.IsDefined(cost.Status)) return false;
            var benefit = benefits[cost.BenefitId].Single();
            var vector = cost.Vector;
            // Explicit null for a relevant unavailable dimension, zero only when
            // not applicable. Do not leak a fabricated final shipment/credit/point award.
            if (CampaignRewardShippingPolicy.Supports(benefit) ? vector.ShippingMinor is not null : vector.ShippingMinor != 0)
                return false;
            if (CampaignRewardCreditPolicy.Supports(benefit) ? vector.DeferredCreditMinor is not null : vector.DeferredCreditMinor != 0)
                return false;
            if (CampaignRewardLoyaltyPolicy.Supports(benefit) ? vector.LoyaltyPoints is not null : vector.LoyaltyPoints != 0)
                return false;
            bool hasMerchandise = CampaignRewardGoodsPolicy.Supports(benefit)
                || CampaignRewardSetPriceScopedPolicy.Supports(benefit) || CampaignRewardEconomicBundlePolicy.Supports(benefit)
                || benefit.Form == CampaignContractRules.Tiered && benefit.Tiers.Any(t => t.Components.Count > 0);
            bool hasGift = CampaignRewardGiftPolicy.Supports(benefit) || CampaignRewardGiftPolicy.SupportsChoice(benefit);
            if (!hasMerchandise && vector.MerchandiseMinor != 0 && cost.Status != CampaignRewardDeferredStatus.Invalid
                || !hasGift && vector.GiftCostMinor != 0) return false;
            if (cost.Portions.Any(p => p.Minor <= 0 || !CampaignRewardMath.IsMinor(p.Minor)
                || p.SellerPartyId == Guid.Empty || p.Dimension is not (CampaignRewardCostDimension.Merchandise or CampaignRewardCostDimension.GiftCost)
                || p.Dimension == CampaignRewardCostDimension.Merchandise && (p.LineId is not Guid line
                    || !paid.TryGetValue(line, out var purchase) || !matched.Contains(line)
                    || purchase.SellerId != p.SellerPartyId || purchase.PriceId != p.PriceId
                    || p.Gift is not null || p.Shipping is not null || (p.TierId is null) != (p.ComponentId is null))
                || p.Dimension == CampaignRewardCostDimension.GiftCost && (p.Gift is not { } row
                    || row.SupplierPartyId != p.SellerPartyId || row.ProposedCostMinor != p.Minor
                    || p.TierId != row.TierId || p.LineId is not null || p.PriceId is not null
                    || p.ComponentId is not null || p.Shipping is not null))
                || cost.Portions.Select(p => (p.Dimension, p.LineId, p.TierId, p.ComponentId, GiftRow: p.Gift?.RowId))
                    .Distinct().Count() != cost.Portions.Count)
                return false;
            bool MatchesCost(CampaignRewardCostDimension dimension, long? amount)
            {
                var portions = cost.Portions.Where(p => p.Dimension == dimension).ToArray();
                return amount is null ? portions.Length == 0
                    : CampaignRewardMath.TrySumMinor(portions.Select(p => p.Minor), out var total) && total == amount;
            }
            if (!MatchesCost(CampaignRewardCostDimension.Merchandise, vector.MerchandiseMinor)
                || !MatchesCost(CampaignRewardCostDimension.GiftCost, vector.GiftCostMinor)) return false;
        }
        return CampaignRewardCostPolicy.MatchesIndependentFunding(terms, facts, marketplace, limits, costs, gifts, choices);
    }

    private static bool SameLimits(CampaignRewardLimitMetadata? actual, CampaignRewardLimitMetadata? expected) =>
        actual is null || expected is null ? actual is null && expected is null
            : (actual with { FunderLimits = expected.FunderLimits }) == expected
                && actual.FunderLimits.SequenceEqual(expected.FunderLimits);
}
