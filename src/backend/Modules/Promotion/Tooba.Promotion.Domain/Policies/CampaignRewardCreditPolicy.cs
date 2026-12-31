using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Cashback v2 is a deferred liability proposal only. It never changes
/// today's merchandise, shipping, tax, or payable and cannot call Wallet.</summary>
public static class CampaignRewardCreditPolicy
{
    private static readonly IReadOnlyList<string> Gates = Array.AsReadOnly(new[]
        { "GATE-COMPOSITION-CONFLICT", "GATE-CREDIT-REDEMPTION-RELEASE" });

    /// <summary>پشتیبانی خانواده و شکل مزیت را بررسی می‌کند.</summary>
    public static bool Supports(BenefitInput b) => b.Form == "single" && b.Family == "cashback";

    /// <summary>مبنای محاسبه مستقل مزیت را آماده می‌کند.</summary>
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

    internal static IReadOnlyList<string> RequiredGates => Gates;

    internal static bool TryTerms(CampaignRewardSnapshotTerms terms, BenefitInput benefit, out long? cap, out long? orderCap)
    {
        cap = null; orderCap = null;
        return ValidTerms(benefit) && terms.Document.Benefits.Count(b => b.BenefitId == benefit.BenefitId) == 1
            && terms.Document.Benefits.Contains(benefit)
            && CampaignRewardDeferredBasisPolicy.TryMoneyCaps(terms, benefit, out cap, out orderCap);
    }

    // Demand before the aggregate campaign order cap. No separate allowance for each credit.
    internal static bool TryRequested(BenefitInput benefit, long netMinor, long? cap, out long award)
    {
        award = netMinor;
        if (!CampaignRewardMath.IsMinor(netMinor) || benefit.CreditKind == "percentage"
            && !CampaignRewardMath.TryPercentage(netMinor, benefit.CreditPercentageBps!.Value, out award)) return false;
        if (benefit.CreditKind == "fixed") award = Math.Min(netMinor, benefit.CreditAmountMinor!.Value);
        if (cap is long limit) award = Math.Min(award, limit);
        return CampaignRewardMath.IsMinor(award);
    }

    internal static bool TryApplyAllowance(long requested, long? orderCap, long? allowance, out long award)
    {
        award = requested;
        if (!CampaignRewardMath.IsMinor(requested)) return false;
        if (orderCap is long order)
        {
            if (allowance is not long remaining || !CampaignRewardMath.IsMinor(remaining) || remaining > order) return false;
            award = Math.Min(award, remaining);
        }
        else if (allowance is not null) return false;
        return true;
    }

    /// <summary>مقدار مزیت را از مبنا و حدود معتبر محاسبه می‌کند.</summary>
    public static CampaignRewardCreditProposal Calculate(CampaignRewardSnapshotTerms terms, BenefitInput benefit,
        CampaignRewardScopeStamp stamp, int? ownerCurrencyScale, CampaignRewardPaidMoneyBasis? paid,
        CampaignRewardSelectedNetBasis? selected)
    {
        CampaignRewardCreditProposal Result(CampaignRewardDeferredStatus status, string reason,
            CampaignRewardCreditCalculation? value = null) => new(stamp, benefit.BenefitId, status, reason, value, Gates);
        if (!TryTerms(terms, benefit, out var cap, out var orderCap))
            return Result(CampaignRewardDeferredStatus.Invalid, "CREDIT_TERMS_INVALID");
        if (ownerCurrencyScale != stamp.CurrencyScale
            || !CampaignRewardDeferredBasisPolicy.TryPaidScope(terms, stamp, paid, out _))
            return Result(CampaignRewardDeferredStatus.Blocked, "CREDIT_PAID_SCOPE_UNPROVED");
        if (selected is null)
            return Result(CampaignRewardDeferredStatus.PendingNetBasis, "CREDIT_PENDING_NET_BASIS");
        if (!CampaignRewardDeferredBasisPolicy.TryResolveNet(terms, stamp, benefit.BenefitId, paid, selected, out var net)
            || net is null)
            return Result(CampaignRewardDeferredStatus.Blocked, "CREDIT_SELECTED_NET_BASIS_UNPROVED");

        if (!TryRequested(benefit, net.NetMinor, cap, out var requested))
            return Result(CampaignRewardDeferredStatus.Invalid, "CREDIT_ARITHMETIC_INVALID");
        if (!TryApplyAllowance(requested, orderCap, selected.RemainingCampaignOrderCapMinor, out var award))
            return Result(CampaignRewardDeferredStatus.Blocked, "CREDIT_SELECTED_ORDER_CAP_UNPROVED");

        return Result(award == 0 ? CampaignRewardDeferredStatus.NoAward : CampaignRewardDeferredStatus.Calculated,
            award == 0 ? "NO_CREDIT_AWARD" : "DEFERRED_CREDIT_PROPOSAL",
            new(net, award, cap, orderCap, selected.RemainingCampaignOrderCapMinor,
                benefit.CreditExpiryKind!, benefit.CreditExpiryDays));
    }
}
