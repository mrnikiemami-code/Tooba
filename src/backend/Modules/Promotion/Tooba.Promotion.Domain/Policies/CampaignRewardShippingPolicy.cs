using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Pure shipping charge math. Never quotes shipping, prices merchandise or
/// infers charge authority from selection identity. S14 owns composition and admission.</summary>
public static class CampaignRewardShippingPolicy
{
    private static readonly IReadOnlyList<string> Gates = Array.AsReadOnly(new[]
        { "GATE-COMPOSITION-CONFLICT", "GATE-SHIPPING-QUOTE-SCOPE" });

    /// <summary>پشتیبانی خانواده و شکل مزیت را بررسی می‌کند.</summary>
    public static bool Supports(BenefitInput b) => b.Form == "single" && b.Family == "shipping_discount";

    /// <summary>محاسبه مستقل مزایا را بدون ایجاد تعهد اجرا می‌کند.</summary>
    public static IReadOnlyList<CampaignRewardShippingProposal> CalculateIndependent(CampaignRewardSnapshotTerms terms,
        CampaignRewardScopeStamp stamp, int? ownerCurrencyScale, DateTimeOffset at,
        IReadOnlyDictionary<Guid, Guid>? authorizedPaidSellers, CampaignRewardShippingSelection? selection)
    {
        var benefits = terms.Document.Benefits.Where(Supports).OrderBy(b => b.BenefitId).ToArray();
        return Array.AsReadOnly(benefits.Select(b => Calculate(terms, b, stamp, ownerCurrencyScale,
            at, authorizedPaidSellers, selection)).ToArray());
    }

    internal static bool MethodCodeValid(string? code) => code is { Length: >= 1 and <= 64 }
        && !string.IsNullOrWhiteSpace(code) && code == code.Trim() && !code.Any(char.IsControl);

    private static bool ValidTerms(BenefitInput b) =>
        Supports(b) && CampaignRewardDeferredBasisPolicy.IsSingleOnce(b)
        && b.CreditVersion is null && b.CreditKind is null && b.CreditPercentageBps is null
        && b.CreditAmountMinor is null && b.CreditExpiryKind is null && b.CreditExpiryDays is null
        && b.LoyaltyVersion is null && b.LoyaltyAwardMode is null && b.LoyaltyFixedPoints is null
        && b.LoyaltyIncrementMinor is null && b.LoyaltyPointsPerIncrement is null
        && (b.ShippingMethodScope == "all_authorized" && b.ShippingMethods is { Count: 0 }
            || b.ShippingMethodScope == "selected" && b.ShippingMethods is { Count: >= 1 and <= 200 }
                && b.ShippingMethods.All(MethodCodeValid)
                && b.ShippingMethods.Distinct(StringComparer.Ordinal).Count() == b.ShippingMethods.Count)
        && (b.ShippingDiscountKind switch
        {
            "free" => b.ShippingPercentageBps is null && b.ShippingAmountMinor is null,
            "percentage" => b.ShippingPercentageBps is >= 1 and <= 10000 && b.ShippingAmountMinor is null,
            "fixed" => b.ShippingPercentageBps is null && b.ShippingAmountMinor is long a
                && a > 0 && CampaignRewardMath.IsMinor(a),
            _ => false
        });

    internal static bool QuoteMatches(CampaignRewardShippingCharge c, CampaignRewardShippingGroup g,
        CampaignRewardShippingSelection selection, Guid cartId, int cartVersion, string currency, int currencyScale,
        DateTimeOffset at) =>
        c.CartId == cartId && c.CartVersion == cartVersion
        && c.SelectionRevision == selection.SelectionRevision && c.GroupId == g.GroupId
        && c.SellerId == g.SellerId && c.MethodCode == g.MethodCode && c.Currency == currency
        && c.CurrencyScale == currencyScale && c.FulfillmentOwnerId != Guid.Empty
        && (c.FulfillmentOwnerKind == "seller" && c.FulfillmentOwnerId == g.SellerId
                && (g.FulfillmentOwnerId is null || g.FulfillmentOwnerId == c.FulfillmentOwnerId)
                && (g.FulfillmentOwnerKind is null || g.FulfillmentOwnerKind == "seller")
            || c.FulfillmentOwnerKind is "platform" or "store"
                && g.FulfillmentOwnerKind == c.FulfillmentOwnerKind && g.FulfillmentOwnerId == c.FulfillmentOwnerId)
        && !string.IsNullOrWhiteSpace(c.CaptureId) && !string.IsNullOrWhiteSpace(c.QuoteId)
        && c.CaptureRevision > 0 && c.ValidFrom <= at && at < c.ValidUntil
        && CampaignRewardMath.IsMinor(c.ChargeMinor);

    /// <summary>مقدار مزیت را از مبنا و حدود معتبر محاسبه می‌کند.</summary>
    public static CampaignRewardShippingProposal Calculate(CampaignRewardSnapshotTerms terms, BenefitInput benefit,
        CampaignRewardScopeStamp stamp, int? ownerCurrencyScale, DateTimeOffset at,
        IReadOnlyDictionary<Guid, Guid>? authorizedPaidSellers, CampaignRewardShippingSelection? selection)
        => CalculateCore(terms, benefit, stamp, ownerCurrencyScale, at, authorizedPaidSellers, selection, true);

    // Selected phase produces the actual demand before the aggregate order cap.
    // Never pre-truncate a protected free/fixed shipping application per benefit.
    internal static CampaignRewardShippingProposal CalculateSelectedDemand(CampaignRewardSnapshotTerms terms, BenefitInput benefit,
        CampaignRewardScopeStamp stamp, int? ownerCurrencyScale, DateTimeOffset at,
        IReadOnlyDictionary<Guid, Guid>? authorizedPaidSellers, CampaignRewardShippingSelection? selection, long? orderCeiling = null)
        => CalculateCore(terms, benefit, stamp, ownerCurrencyScale, at, authorizedPaidSellers, selection, false, orderCeiling);

    private static CampaignRewardShippingProposal CalculateCore(CampaignRewardSnapshotTerms terms, BenefitInput benefit,
        CampaignRewardScopeStamp stamp, int? ownerCurrencyScale, DateTimeOffset at,
        IReadOnlyDictionary<Guid, Guid>? authorizedPaidSellers, CampaignRewardShippingSelection? selection, bool independentOrderCap, long? orderCeiling = null)
    {
        CampaignRewardShippingProposal Result(CampaignRewardDeferredStatus status, string reason,
            CampaignRewardShippingCalculation? value = null) => new(stamp, benefit.BenefitId, status, reason, value, Gates);
        if (orderCeiling is long ceiling && (!CampaignRewardMath.IsMinor(ceiling) || benefit.ShippingDiscountKind != "percentage")
            || !ValidTerms(benefit) || terms.Document.Benefits.Count(b => b.BenefitId == benefit.BenefitId) != 1
            || !terms.Document.Benefits.Contains(benefit)
            || !CampaignRewardDeferredBasisPolicy.TryMoneyCaps(terms, benefit, out var cap, out var orderCap))
            return Result(CampaignRewardDeferredStatus.Invalid, "SHIPPING_TERMS_INVALID");
        if (!CampaignRewardDeferredBasisPolicy.MatchesTerms(stamp, terms) || ownerCurrencyScale != stamp.CurrencyScale
            || authorizedPaidSellers is null || selection is not { Complete: true }
            || selection.CartId != stamp.CartId || selection.CartVersion != stamp.CartVersion
            || selection.SelectionRevision <= 0 || selection.Currency != stamp.Currency
            || selection.Groups is null)
            return Result(CampaignRewardDeferredStatus.Blocked, "SHIPPING_QUOTE_SCOPE_UNPROVED");

        var matched = stamp.MatchedLineIds.ToHashSet();
        if (matched.Any(id => !authorizedPaidSellers.TryGetValue(id, out var seller)
            || seller == Guid.Empty || terms.SellerPartyId is Guid expected && expected != seller))
            return Result(CampaignRewardDeferredStatus.Blocked, "SHIPPING_PAID_SCOPE_UNPROVED");
        var methods = benefit.ShippingMethods.ToHashSet(StringComparer.Ordinal);
        var groups = new HashSet<Guid>();
        var lines = new HashSet<Guid>();
        // Explicit no-shipment facts come from the same server-owned selection; a missing
        // group or blank selection cannot stand in for a digital/non-shippable line.
        foreach (var id in selection.NonShippablePaidLineIds ?? [])
            if (id == Guid.Empty || !lines.Add(id) || !authorizedPaidSellers.TryGetValue(id, out var seller)
                || seller == Guid.Empty)
                return Result(CampaignRewardDeferredStatus.Blocked, "SHIPPING_GROUP_ATTRIBUTION_UNPROVED");
        var eligible = new List<CampaignRewardShippingGroup>();
        var usedQuotes = new HashSet<(string Capture, long Revision, string Quote)>();
        foreach (var group in selection.Groups)
        {
            if (group is null || group.GroupId == Guid.Empty || !groups.Add(group.GroupId) || group.SellerId == Guid.Empty
                || !MethodCodeValid(group.MethodCode) || group.PaidLineIds is not { Count: > 0 }
                || group.PaidLineIds.Any(id => !lines.Add(id) || id == Guid.Empty
                    || !authorizedPaidSellers.TryGetValue(id, out var seller) || seller != group.SellerId))
                return Result(CampaignRewardDeferredStatus.Blocked, "SHIPPING_GROUP_ATTRIBUTION_UNPROVED");

            // A genuinely nonmatching group is not an eligible charge. A partially
            // matching group has no proven split, even if an aggregate quote exists.
            if (!group.PaidLineIds.Any(matched.Contains)
                || benefit.ShippingMethodScope == "selected" && !methods.Contains(group.MethodCode)) continue;
            if (group.PaidLineIds.Any(id => !matched.Contains(id))
                || group.Charge is not { } charge || !QuoteMatches(charge, group, selection, stamp.CartId, stamp.CartVersion,
                    stamp.Currency, stamp.CurrencyScale, at)
                || !usedQuotes.Add((charge.CaptureId, charge.CaptureRevision, charge.QuoteId)))
                return Result(CampaignRewardDeferredStatus.Blocked, "SHIPPING_QUOTE_SCOPE_UNPROVED");
            eligible.Add(group);
        }

        if (!matched.IsSubsetOf(lines))
            return Result(CampaignRewardDeferredStatus.Blocked, "SHIPPING_PAID_COVERAGE_UNPROVED");

        // More than one independently priced group does not establish an approved
        // fixed-money split. Never apply the fixed amount once per shipment.
        if (benefit.ShippingDiscountKind == "fixed" && eligible.Count > 1)
            return Result(CampaignRewardDeferredStatus.Blocked, "SHIPPING_FIXED_GROUP_SCOPE_UNPROVED");
        if (!CampaignRewardMath.TrySumMinor(eligible.Select(g => g.Charge!.ChargeMinor), out var fee))
            return Result(CampaignRewardDeferredStatus.Invalid, "SHIPPING_ARITHMETIC_INVALID");
        long award = fee;
        if (benefit.ShippingDiscountKind == "percentage"
            && !CampaignRewardMath.TryPercentage(fee, benefit.ShippingPercentageBps!.Value, out award))
            return Result(CampaignRewardDeferredStatus.Invalid, "SHIPPING_ARITHMETIC_INVALID");
        if (benefit.ShippingDiscountKind == "fixed") award = Math.Min(fee, benefit.ShippingAmountMinor!.Value);
        if (cap is long limit) award = Math.Min(award, limit);
        // Independent upper bound only; the aggregate order cap is reconciled once
        // across the actual selected plan in S14, not charged here.
        if (independentOrderCap && orderCap is long order) award = Math.Min(award, order);
        if (orderCeiling is long selectedLimit) award = Math.Min(award, selectedLimit);

        var inputs = new List<CampaignRewardAllocationInput>(eligible.Count);
        foreach (var group in eligible)
        {
            long amount = group.Charge!.ChargeMinor;
            if (!CampaignRewardFraction.TryCreate(amount, 1, out var weight))
                return Result(CampaignRewardDeferredStatus.Invalid, "SHIPPING_ARITHMETIC_INVALID");
            inputs.Add(new(group.GroupId, amount, weight));
        }
        if (!CampaignRewardAllocator.TryAllocate(award, inputs, out var allocations))
            return Result(CampaignRewardDeferredStatus.Blocked, "SHIPPING_ALLOCATION_UNPROVED");
        var byId = allocations.ToDictionary(a => a.Id, a => a.Minor);
        var output = eligible.OrderBy(g => g.GroupId).Select(g => new CampaignRewardShippingAllocation(
            g.Charge!, Array.AsReadOnly(g.PaidLineIds.Order().ToArray()), byId[g.GroupId])).ToArray();
        return Result(award == 0 ? CampaignRewardDeferredStatus.NoAward : CampaignRewardDeferredStatus.Calculated,
            award == 0 ? "NO_SHIPPING_AWARD" : "SHIPPING_PROPOSAL",
            new(fee, award, cap, orderCap, Array.AsReadOnly(output)));
    }
}
