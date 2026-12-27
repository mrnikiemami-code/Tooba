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
        bool marketplace)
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
        var plans = terms.Document.FundingPlans.ToLookup(p => (p.PlanScope, p.BenefitId));
        var capRows = (limits.Limits?.FunderLimits ?? []).ToDictionary(r => (r.FunderKind, r.PartyId));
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
                    || purchase.SellerId != p.SellerPartyId || purchase.PriceId != p.PriceId)
                || p.Dimension == CampaignRewardCostDimension.GiftCost && (p.Gift is not { } row
                    || row.SupplierPartyId != p.SellerPartyId || row.ProposedCostMinor != p.Minor)))
                return false;
            bool MatchesCost(CampaignRewardCostDimension dimension, long? amount)
            {
                var portions = cost.Portions.Where(p => p.Dimension == dimension).ToArray();
                return amount is null ? portions.Length == 0
                    : CampaignRewardMath.TrySumMinor(portions.Select(p => p.Minor), out var total) && total == amount;
            }
            if (!MatchesCost(CampaignRewardCostDimension.Merchandise, vector.MerchandiseMinor)
                || !MatchesCost(CampaignRewardCostDimension.GiftCost, vector.GiftCostMinor)) return false;
            var funding = cost.Funding;
            if (!Enum.IsDefined(funding.Status) || funding.Marketplace != marketplace || !funding.ExecutionGates.Contains("GATE-BUDGET-FUNDING-RESIDUAL-REFUND"))
                return false;
            if (funding.Status != CampaignRewardFundingStatus.Provisional)
            {
                if (funding.Shares.Count != 0 || funding.Status == CampaignRewardFundingStatus.NotRequiredForZeroAward
                    && (vector.MonetaryValuationUnproved || cost.Portions.Count != 0)) return false;
                continue;
            }
            if (cost.Status != CampaignRewardDeferredStatus.Calculated || vector.MonetaryValuationUnproved
                || limits.Limits is null || funding.PlanId is not Guid planId || planId == Guid.Empty
                || funding.Shares.Any(s => s.PlanId != planId || s.AllocationId == Guid.Empty || s.Minor <= 0
                    || !CampaignRewardMath.IsMinor(s.Minor) || s.AttributedSellerPartyId == Guid.Empty
                    || s.PartyType is not ("platform" or "seller")
                    || s.PartyType == "seller" && (!marketplace || s.ProviderPartyId != s.AttributedSellerPartyId)
                    || s.PartyType == "platform" && s.ProviderPartyId is not null
                    || s.Dimension is not (CampaignRewardCostDimension.Merchandise or CampaignRewardCostDimension.GiftCost)))
                return false;
            var defaults = plans[("campaign_default", null)].ToArray();
            var overrides = plans[("benefit_override", cost.BenefitId)].ToArray();
            if (defaults.Length != 1 || overrides.Length > 1) return false;
            var plan = overrides.SingleOrDefault() ?? defaults[0];
            if (plan.PlanId != planId) return false;
            foreach (var share in funding.Shares)
            {
                if (share.AllocationOrder < 0 || share.AllocationOrder >= plan.Allocations.Count) return false;
                var allocation = plan.Allocations[share.AllocationOrder];
                var rule = capRows.GetValueOrDefault((share.PartyType, share.ProviderPartyId));
                if (rule is null && share.PartyType == "seller") rule = capRows.GetValueOrDefault(("seller", null));
                if (allocation.AllocationId != share.AllocationId || allocation.PartyType != share.PartyType
                    || share.Limit.LimitId != rule?.LimitId || share.Limit.CapMinor != rule?.CapMinor) return false;
            }
            var attributed = cost.Portions.GroupBy(p => (p.Dimension, p.SellerPartyId))
                .ToDictionary(g => g.Key, g => g.Select(p => p.Minor).ToArray());
            var fundedBySeller = funding.Shares.GroupBy(s => (s.Dimension, s.AttributedSellerPartyId))
                .ToDictionary(g => g.Key, g => g.Select(s => s.Minor).ToArray());
            if (attributed.Count != fundedBySeller.Count || attributed.Any(kv =>
                !fundedBySeller.TryGetValue(kv.Key, out var shares)
                || !CampaignRewardMath.TrySumMinor(kv.Value, out var expense)
                || !CampaignRewardMath.TrySumMinor(shares, out var financed) || expense != financed)) return false;
            foreach (var d in new[] { CampaignRewardCostDimension.Merchandise, CampaignRewardCostDimension.GiftCost })
                if (!CampaignRewardMath.TrySumMinor(cost.Portions.Where(p => p.Dimension == d).Select(p => p.Minor), out var amount)
                    || !CampaignRewardMath.TrySumMinor(funding.Shares.Where(s => s.Dimension == d).Select(s => s.Minor), out var funded)
                    || amount != funded) return false;
        }
        return true;
    }

    private static bool SameLimits(CampaignRewardLimitMetadata? actual, CampaignRewardLimitMetadata? expected) =>
        actual is null || expected is null ? actual is null && expected is null
            : (actual with { FunderLimits = expected.FunderLimits }) == expected
                && actual.FunderLimits.SequenceEqual(expected.FunderLimits);
}
