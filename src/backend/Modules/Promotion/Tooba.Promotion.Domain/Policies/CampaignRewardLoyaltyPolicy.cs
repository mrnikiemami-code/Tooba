using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Loyalty v2: exact integer points on final selected net merchandise only.
/// The program and funding owner remain gated; no monetary conversion or economic grant.</summary>
public static class CampaignRewardLoyaltyPolicy
{
    private static readonly IReadOnlyList<string> Gates = Array.AsReadOnly(new[]
        { "GATE-COMPOSITION-CONFLICT", "GATE-LOYALTY-PROGRAM-FUNDING" });

    /// <summary>Checks whether the benefit is a single-form loyalty-points benefit.</summary>
    public static bool Supports(BenefitInput b) => b.Form == "single" && b.Family == "loyalty_points";

    /// <summary>Prepares an independently valued loyalty proposal for each supported benefit.</summary>
    public static IReadOnlyList<CampaignRewardLoyaltyProposal> PrepareIndependent(CampaignRewardSnapshotTerms terms,
        CampaignRewardScopeStamp stamp, int? ownerCurrencyScale, CampaignRewardPaidMoneyBasis? paid) =>
        Array.AsReadOnly(terms.Document.Benefits.Where(Supports).OrderBy(b => b.BenefitId)
            .Select(b => Calculate(terms, b, stamp, ownerCurrencyScale, paid, null)).ToArray());

    private static bool ValidTerms(BenefitInput b) =>
        Supports(b) && CampaignRewardDeferredBasisPolicy.IsSingleOnce(b)
        && b.ShippingMethods is { Count: 0 } && b.ShippingDiscountKind is null && b.ShippingMethodScope is null
        && b.ShippingPercentageBps is null && b.ShippingAmountMinor is null
        && b.CreditVersion is null && b.CreditKind is null && b.CreditPercentageBps is null
        && b.CreditAmountMinor is null && b.CreditExpiryKind is null && b.CreditExpiryDays is null
        && b.LoyaltyVersion == 2
        && (b.LoyaltyAwardMode switch
        {
            "fixed" => b.LoyaltyFixedPoints is > 0 && b.LoyaltyIncrementMinor is null
                && b.LoyaltyPointsPerIncrement is null,
            "per_spend_increment" => b.LoyaltyFixedPoints is null && b.LoyaltyIncrementMinor is long increment
                && increment > 0 && CampaignRewardMath.IsMinor(increment) && b.LoyaltyPointsPerIncrement is > 0,
            _ => false
        });

    private static bool TryPointsCap(BenefitInput b, out long? cap)
    {
        cap = null;
        if (b.Caps is null || b.Caps.Count > 1) return false;
        if (b.Caps.Count == 1)
        {
            var row = b.Caps[0];
            if (row is null || row.BenefitId != b.BenefitId || row.Unit != "points"
                || !CampaignContractRules.IsValidBenefitCapShape(row)) return false;
            cap = row.CapAmount;
        }
        return true;
    }

    /// <summary>Calculates one loyalty-points proposal from proven terms and selected net merchandise.</summary>
    public static CampaignRewardLoyaltyProposal Calculate(CampaignRewardSnapshotTerms terms, BenefitInput benefit,
        CampaignRewardScopeStamp stamp, int? ownerCurrencyScale, CampaignRewardPaidMoneyBasis? paid,
        CampaignRewardSelectedNetBasis? selected)
    {
        CampaignRewardLoyaltyProposal Result(CampaignRewardDeferredStatus status, string reason,
            CampaignRewardLoyaltyCalculation? value = null) => new(stamp, benefit.BenefitId, status, reason, value, Gates);
        if (!ValidTerms(benefit) || terms.Document.Limits is null
            || terms.Document.Benefits.Count(b => b.BenefitId == benefit.BenefitId) != 1
            || !terms.Document.Benefits.Contains(benefit) || !TryPointsCap(benefit, out var cap))
            return Result(CampaignRewardDeferredStatus.Invalid, "LOYALTY_TERMS_INVALID");
        if (ownerCurrencyScale != stamp.CurrencyScale
            || !CampaignRewardDeferredBasisPolicy.TryPaidScope(terms, stamp, paid, out _))
            return Result(CampaignRewardDeferredStatus.Blocked, "LOYALTY_PAID_SCOPE_UNPROVED");
        if (selected is null)
            return Result(CampaignRewardDeferredStatus.PendingNetBasis, "LOYALTY_PENDING_NET_BASIS");
        if (!CampaignRewardDeferredBasisPolicy.TryResolveNet(terms, stamp, benefit.BenefitId, paid, selected, out var net)
            || net is null)
            return Result(CampaignRewardDeferredStatus.Blocked, "LOYALTY_SELECTED_NET_BASIS_UNPROVED");

        long? increments = null;
        Int128 requested = 0;
        if (benefit.LoyaltyAwardMode == "per_spend_increment")
        {
            increments = net.NetMinor / benefit.LoyaltyIncrementMinor!.Value;
            // Exact wide product of bounded long/int inputs. Apply the authored
            // points cap before checking the output representation; no wrap or truncation.
            requested = (Int128)increments.Value * benefit.LoyaltyPointsPerIncrement!.Value;
        }
        else if (net.NetMinor > 0)
            requested = benefit.LoyaltyFixedPoints!.Value;
        if (cap is long limit && requested > limit) requested = limit;
        // Integer points are not minor currency units. The internal representation
        // is Int64, independent of the monetary bound; overflow fails closed.
        if (requested < 0 || requested > long.MaxValue)
            return Result(CampaignRewardDeferredStatus.Invalid, "LOYALTY_POINTS_OVERFLOW");
        long points = checked((long)requested);
        // Never inspect RemainingCampaignOrderCapMinor here: §10 excludes points
        // from this monetary limit. Funding cannot assume positive points cost zero.
        return Result(points == 0 ? CampaignRewardDeferredStatus.NoAward : CampaignRewardDeferredStatus.Calculated,
            points == 0 ? "NO_LOYALTY_AWARD" : "LOYALTY_POINTS_PROPOSAL",
            new(net, points, increments, cap, points == 0
                ? CampaignRewardLoyaltyFundingStatus.NotRequiredForZeroAward
                : CampaignRewardLoyaltyFundingStatus.OwnerValuationUnproved));
    }
}
