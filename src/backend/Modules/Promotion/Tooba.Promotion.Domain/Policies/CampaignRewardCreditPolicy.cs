using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Cashback v2 is a deferred liability proposal only. It never changes
/// today's merchandise, shipping, tax, or payable and cannot call Wallet.</summary>
public static class CampaignRewardCreditPolicy
{
    private static readonly IReadOnlyList<string> Gates = Array.AsReadOnly(new[]
        { "GATE-COMPOSITION-CONFLICT", "GATE-CREDIT-REDEMPTION-RELEASE" });

    /// <summary>Checks whether the benefit is a single-form cashback benefit.</summary>
    public static bool Supports(BenefitInput b) => b.Form == "single" && b.Family == "cashback";

    /// <summary>Prepares an independently valued deferred credit proposal for each supported benefit.</summary>
    public static IReadOnlyList<CampaignRewardCreditProposal> PrepareIndependent(CampaignRewardSnapshotTerms terms,
        CampaignRewardScopeStamp stamp, int? ownerCurrencyScale, CampaignRewardPaidMoneyBasis? paid) =>
        Array.AsReadOnly(terms.Document.Benefits.Where(Supports).OrderBy(b => b.BenefitId)
            .Select(b => Calculate(terms, b, stamp, ownerCurrencyScale, paid, null)).ToArray());

    private static bool ValidTerms(BenefitInput b) =>
        Supports(b) && CampaignRewardDeferredBasisPolicy.IsSingleOnce(b)
        && b.ShippingMethods is { Count: 0 } && b.ShippingDiscountKind is null && b.ShippingMethodScope is null
        && b.ShippingPercentageBps is null && b.ShippingAmountMinor is null
        && b.LoyaltyVersion is null && b.LoyaltyAwardMode is null && b.LoyaltyFixedPoints is null
        && b.LoyaltyIncrementMinor is null && b.LoyaltyPointsPerIncrement is null
        && b.CreditVersion == 2
        && (b.CreditExpiryKind == "never" && b.CreditExpiryDays is null
            || b.CreditExpiryKind == "days" && b.CreditExpiryDays is > 0)
        && (b.CreditKind switch
        {
            "percentage" => b.CreditPercentageBps is >= 1 and <= 10000 && b.CreditAmountMinor is null,
            "fixed" => b.CreditPercentageBps is null && b.CreditAmountMinor is long a
                && a > 0 && CampaignRewardMath.IsMinor(a),
            _ => false
        });

    /// <summary>Calculates one deferred credit proposal from proven terms and selected net merchandise.</summary>
    public static CampaignRewardCreditProposal Calculate(CampaignRewardSnapshotTerms terms, BenefitInput benefit,
        CampaignRewardScopeStamp stamp, int? ownerCurrencyScale, CampaignRewardPaidMoneyBasis? paid,
        CampaignRewardSelectedNetBasis? selected)
    {
        CampaignRewardCreditProposal Result(CampaignRewardDeferredStatus status, string reason,
            CampaignRewardCreditCalculation? value = null) => new(stamp, benefit.BenefitId, status, reason, value, Gates);
        if (!ValidTerms(benefit) || terms.Document.Benefits.Count(b => b.BenefitId == benefit.BenefitId) != 1
            || !terms.Document.Benefits.Contains(benefit)
            || !CampaignRewardDeferredBasisPolicy.TryMoneyCaps(terms, benefit, out var cap, out var orderCap))
            return Result(CampaignRewardDeferredStatus.Invalid, "CREDIT_TERMS_INVALID");
        if (ownerCurrencyScale != stamp.CurrencyScale
            || !CampaignRewardDeferredBasisPolicy.TryPaidScope(terms, stamp, paid, out _))
            return Result(CampaignRewardDeferredStatus.Blocked, "CREDIT_PAID_SCOPE_UNPROVED");
        if (selected is null)
            return Result(CampaignRewardDeferredStatus.PendingNetBasis, "CREDIT_PENDING_NET_BASIS");
        if (!CampaignRewardDeferredBasisPolicy.TryResolveNet(terms, stamp, benefit.BenefitId, paid, selected, out var net)
            || net is null)
            return Result(CampaignRewardDeferredStatus.Blocked, "CREDIT_SELECTED_NET_BASIS_UNPROVED");

        // The canonical S11 cashback publish invariant explicitly caps fixed credit
        // at eligible net merchandise. No other fixed-amount policy is invented.
        long award = net.NetMinor;
        if (benefit.CreditKind == "percentage"
            && !CampaignRewardMath.TryPercentage(net.NetMinor, benefit.CreditPercentageBps!.Value, out award))
            return Result(CampaignRewardDeferredStatus.Invalid, "CREDIT_ARITHMETIC_INVALID");
        if (benefit.CreditKind == "fixed") award = Math.Min(net.NetMinor, benefit.CreditAmountMinor!.Value);
        if (cap is long limit) award = Math.Min(award, limit);
        if (orderCap is long order)
        {
            // Do not treat the total order cap as remaining capacity for every benefit.
            if (selected.RemainingCampaignOrderCapMinor is not long allowance
                || !CampaignRewardMath.IsMinor(allowance) || allowance > order)
                return Result(CampaignRewardDeferredStatus.Blocked, "CREDIT_SELECTED_ORDER_CAP_UNPROVED");
            award = Math.Min(award, allowance);
        }
        else if (selected.RemainingCampaignOrderCapMinor is not null)
            return Result(CampaignRewardDeferredStatus.Blocked, "CREDIT_SELECTED_ORDER_CAP_UNPROVED");

        return Result(award == 0 ? CampaignRewardDeferredStatus.NoAward : CampaignRewardDeferredStatus.Calculated,
            award == 0 ? "NO_CREDIT_AWARD" : "DEFERRED_CREDIT_PROPOSAL",
            new(net, award, cap, orderCap, selected.RemainingCampaignOrderCapMinor,
                benefit.CreditExpiryKind!, benefit.CreditExpiryDays));
    }
}
