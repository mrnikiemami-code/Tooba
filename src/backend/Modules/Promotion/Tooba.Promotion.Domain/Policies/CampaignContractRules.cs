using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Frozen S11 lifecycle names and allowed transition matrix (mirrors the database guard).</summary>
public static class CampaignContractLifecycles
{
    /// <summary>Editable draft state.</summary>
    public const string Draft = "draft";
    /// <summary>Confirmed immutable contract state.</summary>
    public const string Confirmed = "confirmed";
    /// <summary>Published state.</summary>
    public const string Published = "published";
    /// <summary>Active execution state (still owner-gated).</summary>
    public const string Active = "active";
    /// <summary>Ended by expiry.</summary>
    public const string Expired = "expired";
    /// <summary>Withdrawn by an authorized actor.</summary>
    public const string Withdrawn = "withdrawn";
    /// <summary>Replaced by a newer revision.</summary>
    public const string Superseded = "superseded";

    /// <summary>All frozen lifecycle states.</summary>
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
        { Draft, Confirmed, Published, Active, Expired, Withdrawn, Superseded };

    /// <summary>Exact transition matrix enforced by promotion.fn_contract_revision_guard.</summary>
    public static bool IsAllowedTransition(string from, string to) =>
        All.Contains(from) && All.Contains(to) && (from, to) switch
        {
            (Draft, Confirmed) => true,
            (Draft, Withdrawn) => true,
            (Confirmed, Published) => true,
            (Confirmed, Superseded) => true,
            (Confirmed, Withdrawn) => true,
            (Published, Active) => true,
            (Published, Expired) => true,
            (Published, Withdrawn) => true,
            (Published, Superseded) => true,
            (Active, Expired) => true,
            (Active, Withdrawn) => true,
            (Active, Superseded) => true,
            _ => false,
        };
}

/// <summary>Structural, financing and gate rules for the S11 frozen contract.</summary>
public static class CampaignContractRules
{
    /// <summary>Single-receipt benefit form.</summary>
    public const string Single = "single";
    /// <summary>Tiered-receipt benefit form.</summary>
    public const string Tiered = "tiered";

    /// <summary>Allowed single-form benefit families.</summary>
    public static readonly IReadOnlySet<string> Families = new HashSet<string>(StringComparer.Ordinal)
        { "percentage_off", "fixed_amount_off", "set_price", "gift_product", "gift_bundle",
          "gift_choice", "shipping_discount", "cashback", "loyalty_points" };

    /// <summary>Raises the standard campaign validation failure.</summary>
    public static void Invalid() =>
        throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

    /// <summary>Normalizes an authored coupon code: trim, remove internal whitespace and uppercase.</summary>
    public static string? NormalizeCouponCode(string? raw)
    {
        var value = PromotionCouponNormalizer.Normalize(raw);
        return value.Length == 0 ? null : value;
    }

    /// <summary>Amount of minor-unit funding shares using largest-remainder apportionment.</summary>
    public static long[] AllocateShares(long totalMinor, IReadOnlyList<int?> sharesBps)
    {
        if (totalMinor < 0 || sharesBps.Count == 0) Invalid();
        var bps = sharesBps.Select(x => x ?? 0).ToArray();
        if (bps.Any(x => x is < 0 or > 10000) || bps.Sum() != 10000) Invalid();
        var amounts = new long[bps.Length];
        var remainders = new decimal[bps.Length];
        long assigned = 0;
        for (var i = 0; i < bps.Length; i++)
        {
            var exact = (decimal)totalMinor * bps[i] / 10000m;
            amounts[i] = (long)decimal.Floor(exact);
            remainders[i] = exact - amounts[i];
            assigned += amounts[i];
        }
        var leftover = totalMinor - assigned;
        foreach (var i in Enumerable.Range(0, bps.Length)
                     .OrderByDescending(i => remainders[i]).ThenBy(i => i).Take((int)leftover))
            amounts[i]++;
        return amounts;
    }

    /// <summary>Authorized gift unit value multiplied by awarded quantity, rounded half away from zero.</summary>
    public static long ComputeAuthorizedGiftValueMinor(long unitValueMinor, decimal awardedQuantity,
        string basis)
    {
        if (unitValueMinor <= 0 || awardedQuantity <= 0) Invalid();
        if (basis is not ("per_unit" or "per_package")) Invalid();
        if (awardedQuantity > (long.MaxValue + 0.5m) / unitValueMinor) Invalid();
        var value = decimal.Round(unitValueMinor * awardedQuantity, 0, MidpointRounding.AwayFromZero);
        if (value > long.MaxValue) Invalid();
        return (long)value;
    }

    /// <summary>Marketplace defines the gift reference Offer only where the marketplace funds the same gift benefit.</summary>
    public static string ExpectedGiftOfferAuthority(IReadOnlyList<FundingAllocationInput> planAllocations) =>
        planAllocations.Any(x => x.PartyType == "platform" && (x.ShareBps ?? 10000) > 0)
            ? "marketplace" : "supplier";

    /// <summary>Validates funding plan shape and per-mode share rules for one plan.</summary>
    public static void ValidatePlan(FundingPlanInput plan, Guid? campaignSellerPartyId,
        IReadOnlySet<Guid> benefitIds, IReadOnlySet<Guid> eligiblePartnerIds)
    {
        if (plan.PlanId == Guid.Empty || plan.Mode is not ("platform" or "seller" or "partner" or "shared")) Invalid();
        if (plan.PlanScope == "campaign_default" && plan.BenefitId is not null) Invalid();
        if (plan.PlanScope == "benefit_override" && (plan.BenefitId is null || !benefitIds.Contains(plan.BenefitId.Value)))
            Invalid();
        if (plan.PlanScope is not ("campaign_default" or "benefit_override")) Invalid();
        var allocations = plan.Allocations ?? [];
        if (allocations.Count == 0) Invalid();
        if (allocations.Select(a => a.AllocationId).Distinct().Count() != allocations.Count) Invalid();
        if (allocations.Any(a => a.AllocationId == Guid.Empty
            || a.PartyType is not ("platform" or "seller" or "partner")
            || a.ShareBps is < 0 or > 10000
            || a.PartyId == Guid.Empty
            || (a.PartyType is "platform" or "seller" && a.PartyId is not null)))
            Invalid();
        var partnerParties = allocations.Where(a => a.PartyType == "partner").Select(a => a.PartyId).ToArray();
        if (partnerParties.Any(p => p is null || !eligiblePartnerIds.Contains(p.Value))) Invalid();
        if (partnerParties.Distinct().Count() != partnerParties.Length) Invalid();
        switch (plan.Mode)
        {
            case "platform":
                if (allocations.Count != 1 || allocations[0].PartyType != "platform"
                    || allocations[0].ShareBps is not (null or 10000)) Invalid();
                break;
            case "seller":
                if (allocations.Count != 1 || allocations[0].PartyType != "seller"
                    || (allocations[0].PartyId is not null && allocations[0].PartyId != campaignSellerPartyId)
                    || allocations[0].ShareBps is not (null or 10000)) Invalid();
                break;
            case "partner":
                if (allocations.Count != 1 || allocations[0].PartyType != "partner" || allocations[0].PartyId is null
                    || allocations[0].ShareBps is not (null or 10000)) Invalid();
                break;
            case "shared":
                if (allocations.Count < 2
                    || allocations.Any(a => a.ShareBps is null or < 1)
                    || allocations.Sum(a => a.ShareBps!.Value) != 10000
                    || allocations.Count(a => a.PartyType == "platform") > 1
                    || allocations.Count(a => a.PartyType == "seller") > 1)
                    Invalid();
                break;
        }
    }

    /// <summary>Validates the complete contract document structure and references.</summary>
    public static void ValidateDocument(CampaignContractDocument document, Guid? campaignSellerPartyId,
        IReadOnlySet<Guid> eligiblePartnerIds)
    {
        if (document is null || document.Currency is null || document.Currency.Length != 3) Invalid();
        var currency = document.Currency.Trim().ToUpperInvariant();
        if (currency.Length != 3 || currency.Any(c => c is < 'A' or > 'Z')) Invalid();
        var benefits = document.Benefits ?? [];
        if (benefits.Count == 0 || benefits.Any(b => b is null)) Invalid();
        if (benefits.Select(b => b.BenefitId).Distinct().Count() != benefits.Count) Invalid();
        var benefitIds = benefits.Select(b => b.BenefitId).ToHashSet();
        foreach (var b in benefits)
        {
            CampaignScopedPriceMatrix.RequireShape(b, requireBinding: false);
            if (b.RepeatStep is { } step && !CampaignQuantity.IsExactAtAnyScale(step, 6)) Invalid();
            var gifts = b.GiftItems ?? [];
            var targets = b.SetPriceTargets ?? [];
            var combos = b.CombinationItems ?? [];
            var shipping = b.ShippingMethods ?? [];
            var tiers = b.Tiers ?? [];
            var caps = b.Caps ?? [];
            if (gifts.Any(g => g is null) || targets.Any(t => t is null) || combos.Any(c => c is null)
                || shipping.Any(string.IsNullOrWhiteSpace) || tiers.Any(t => t is null) || caps.Any(c => c is null))
                Invalid();
            if (gifts.Select(g => g.RowId).Distinct().Count() != gifts.Count || gifts.Any(g => g.RowId == Guid.Empty))
                Invalid();
            foreach (var g in gifts)
            {
                if (g.RowKind == "offer")
                {
                    if (g.OfferId is null || g.OfferId == Guid.Empty || g.BundleId is not null
                        || g.BundleRevision is not null) Invalid();
                }
                else if (g.RowKind == "bundle")
                {
                    if (g.OfferId is null || g.OfferId == Guid.Empty || g.BundleId is null
                        || g.BundleId == Guid.Empty || g.BundleRevision is null or < 1) Invalid();
                }
                else Invalid();
                if (!CampaignQuantity.IsExactAtAnyScale(g.Quantity, g.RowKind == "bundle" ? 0 : 6)) Invalid();
            }
            if (gifts.Where(g => g.RowKind == "offer").Select(g => g.OfferId).Distinct().Count()
                    != gifts.Count(g => g.RowKind == "offer")
                || gifts.Where(g => g.RowKind == "bundle").Select(g => (g.BundleId, g.BundleRevision)).Distinct().Count()
                    != gifts.Count(g => g.RowKind == "bundle"))
                Invalid();
            if (targets.Any(t => t.TargetId == Guid.Empty || !CampaignScopedPriceMatrix.HasValidTargetKey(t)
                    || t.SpecialPriceMinor <= 0 || t.TargetKind == "bundle" && b.SetPriceScopeMode != "items")
                || targets.Select(t => t.TargetId).Distinct().Count() != targets.Count
                || targets.Select(CampaignScopedPriceMatrix.TargetKey).Distinct().Count() != targets.Count)
                Invalid();
            if (targets.Any(t => t.Currency is null || t.Currency.Trim().ToUpperInvariant().Length != 3
                || t.Currency.Trim().ToUpperInvariant().Any(c => c is < 'A' or > 'Z')))
                Invalid();
            if (combos.Any(c => c.CombinationItemId == Guid.Empty || c.ProductId == Guid.Empty
                    || c.RequiredQuantity < 1)
                || combos.Select(c => c.CombinationItemId).Distinct().Count() != combos.Count
                || combos.Select(c => c.ProductId).Distinct().Count() != combos.Count)
                Invalid();
            if (shipping.Select(s => s.Trim()).Distinct(StringComparer.Ordinal).Count() != shipping.Count
                || shipping.Any(s => s.Trim().Length > 64))
                Invalid();
            if (b.Form == Single)
            {
                if (tiers.Count > 0) Invalid();
                switch (b.Family)
                {
                    case "gift_product":
                        if (gifts.Count is < 1 or > 20
                            || targets.Count > 0 || combos.Count > 0 || shipping.Count > 0) Invalid();
                        break;
                    case "gift_choice":
                        if (gifts.Count is < 1 or > 20 || b.ChooseCount != 1
                            || gifts.Any(g => g.Quantity != 1)
                            || targets.Count > 0 || combos.Count > 0 || shipping.Count > 0) Invalid();
                        break;
                    case "gift_bundle":
                        if (gifts.Count is < 1 or > 20 || gifts.Any(g => g.RowKind != "bundle")
                            || targets.Count > 0 || combos.Count > 0 || shipping.Count > 0) Invalid();
                        break;
                    case "set_price":
                        if (b.SetPriceVariant == "unit")
                        {
                            if (targets.Count is < 1 or > 60 || gifts.Count > 0 || combos.Count > 0
                                || shipping.Count > 0) Invalid();
                        }
                        else if (b.SetPriceVariant == "bundle")
                        {
                            if (targets.Count > 0 || gifts.Count > 0 || combos.Count > 0 || shipping.Count > 0
                                || b.BundleId is null || b.BundleRevision is null) Invalid();
                        }
                        else Invalid();
                        break;
                    case "shipping_discount":
                        if (b.ShippingMethodScope == "selected")
                        {
                            if (shipping.Count is < 1 or > 200) Invalid();
                        }
                        else if (shipping.Count > 0) Invalid();
                        if (gifts.Count > 0 || targets.Count > 0 || combos.Count > 0) Invalid();
                        break;
                    case "fixed_amount_off":
                        if (b.FixedMode == "repeating_combination")
                        {
                            if (combos.Count is < 1 or > 50) Invalid();
                        }
                        else if (combos.Count > 0) Invalid();
                        if (gifts.Count > 0 || targets.Count > 0 || shipping.Count > 0) Invalid();
                        break;
                    case "percentage_off":
                    case "cashback":
                    case "loyalty_points":
                        if (gifts.Count > 0 || targets.Count > 0 || combos.Count > 0 || shipping.Count > 0) Invalid();
                        break;
                    default:
                        Invalid();
                        break;
                }
            }
            else if (b.Form == Tiered)
            {
                if (gifts.Count > 0 || targets.Count > 0 || combos.Count > 0 || shipping.Count > 0) Invalid();
                if (b.TierBasis == "quantity" && b.QuantityPrecision is not (>= 0 and <= 6)) Invalid();
                ValidateTiers(tiers, b.TierBasis ?? "", b.QuantityPrecision);
                foreach (var tier in tiers)
                {
                    var componentIds = new HashSet<Guid>();
                    var componentKinds = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var c in tier.Components)
                    {
                        if (!componentIds.Add(c.ComponentId)) Invalid();
                        if (!componentKinds.Add(c.ComponentKind)) Invalid();
                        if (c.ComponentKind == "percentage")
                        {
                            if (c.PercentageBps is null or < 0 or > 10000 || c.AmountMinor is not null) Invalid();
                        }
                        else if (c.ComponentKind == "fixed")
                        {
                            if (c.AmountMinor is null or <= 0 || c.PercentageBps is not null) Invalid();
                        }
                        else Invalid();
                    }
                    if (tier.Gifts.Count > 20) Invalid();
                    var tierGiftRowIds = new HashSet<Guid>();
                    foreach (var g in tier.Gifts)
                    {
                        if (!tierGiftRowIds.Add(g.RowId)) Invalid();
                        if (g.RowKind == "offer")
                        {
                            if (g.OfferId is null || g.OfferId == Guid.Empty || g.BundleId is not null
                                || g.BundleRevision is not null) Invalid();
                        }
                        else if (g.RowKind == "bundle")
                        {
                            if (g.OfferId is null || g.OfferId == Guid.Empty || g.BundleId is null
                                || g.BundleId == Guid.Empty || g.BundleRevision is null or < 1) Invalid();
                        }
                        else Invalid();
                        if (!CampaignQuantity.IsExactAtAnyScale(g.Quantity, g.RowKind == "bundle" ? 0 : 6)) Invalid();
                    }
                    if (tier.Gifts.Where(g => g.RowKind == "offer").Select(g => g.OfferId).Distinct().Count()
                            != tier.Gifts.Count(g => g.RowKind == "offer")
                        || tier.Gifts.Where(g => g.RowKind == "bundle").Select(g => (g.BundleId, g.BundleRevision))
                            .Distinct().Count() != tier.Gifts.Count(g => g.RowKind == "bundle"))
                        Invalid();
                    var capIds = new HashSet<Guid>();
                    var capKeys = new HashSet<(string, Guid?, Guid?, string)>();
                    foreach (var cap in tier.Caps ?? [])
                    {
                        if (cap.CapId == Guid.Empty || !capIds.Add(cap.CapId)
                            || !capKeys.Add((cap.TargetKind, cap.ComponentId, cap.TierGiftId, cap.Unit))
                            || cap.CapAmount is < 0 or > 9007199254740991L) Invalid();
                        if (cap.TargetKind == "component")
                        {
                            if (cap.ComponentId is null || !componentIds.Contains(cap.ComponentId.Value)
                                || cap.TierGiftId is not null || cap.Unit != "money") Invalid();
                        }
                        else if (cap.TargetKind == "gift_row")
                        {
                            if (cap.TierGiftId is null || !tierGiftRowIds.Contains(cap.TierGiftId.Value)
                                || cap.ComponentId is not null || cap.Unit != "count") Invalid();
                        }
                        else if (cap.TargetKind == "aggregate")
                        {
                            if (cap.ComponentId is not null || cap.TierGiftId is not null || cap.Unit != "money"
                                || tier.Components.Count < 2) Invalid();
                        }
                        else Invalid();
                    }
                }
            }
            else Invalid();
            if (caps.Any(c => c.BenefitId != b.BenefitId || !IsValidBenefitCapShape(c)
                    || !IsBenefitCapApplicable(b, c.Unit))
                || caps.Select(c => c.Unit).Distinct(StringComparer.Ordinal).Count() != caps.Count)
                Invalid();
        }
        var plans = document.FundingPlans ?? [];
        if (plans.Any(p => p is null)) Invalid();
        if (plans.Select(p => p.PlanId).Distinct().Count() != plans.Count
            || plans.SelectMany(p => p.Allocations ?? []).Select(a => a.AllocationId).Distinct().Count()
                != plans.Sum(p => (p.Allocations ?? []).Count))
            Invalid();
        if (plans.Count(p => p.PlanScope == "campaign_default") != 1) Invalid();
        if (plans.Where(p => p.PlanScope == "benefit_override").Select(p => p.BenefitId).Distinct().Count()
            != plans.Count(p => p.PlanScope == "benefit_override")) Invalid();
        foreach (var plan in plans) ValidatePlan(plan, campaignSellerPartyId, benefitIds, eligiblePartnerIds);
        var limits = document.Limits;
        if (limits is null) Invalid();
        var funderLimits = limits!.FunderLimits ?? [];
        if (funderLimits.Any(f => f is null)) Invalid();
        if (funderLimits.Select(f => f.LimitId).Distinct().Count() != funderLimits.Count
            || funderLimits.Any(f => f.LimitId == Guid.Empty || f.PartyId == Guid.Empty
                || f.FunderKind is not ("platform" or "seller" or "partner") || f.CapMinor is < 0)
            || funderLimits.Count(f => f.FunderKind == "platform") > 1
            || funderLimits.Count(f => f.FunderKind == "seller" && f.PartyId is null) > 1
            || funderLimits.Where(f => f.FunderKind == "seller" && f.PartyId is not null)
                .Select(f => f.PartyId).Distinct().Count()
                    != funderLimits.Count(f => f.FunderKind == "seller" && f.PartyId is not null)
            || funderLimits.Where(f => f.FunderKind == "partner").Select(f => f.PartyId).Distinct().Count()
                != funderLimits.Count(f => f.FunderKind == "partner")
            || funderLimits.Any(f => f.FunderKind == "platform" && f.PartyId is not null)
            || funderLimits.Any(f => f.FunderKind == "partner"
                && (f.PartyId is null || !eligiblePartnerIds.Contains(f.PartyId.Value))))
            Invalid();
    }

    /// <summary>Inclusive tier bounds must be ordered and never overlap within one benefit.</summary>
    public static void ValidateTiers(IReadOnlyList<TierInput> tiers, string benefitBasis, short? quantityPrecision = null)
    {
        if (tiers.Count == 0) Invalid();
        decimal previousTo = -1m;
        foreach (var tier in tiers)
        {
            if (tier.TierId == Guid.Empty || tier.Basis != benefitBasis) Invalid();
            var from = tier.Basis == "quantity" ? tier.QuantityFrom : tier.SpendFromMinor;
            var to = tier.Basis == "quantity" ? tier.QuantityTo : tier.SpendToMinor;
            if (from is null || to is null || from <= 0 || to < from) Invalid();
            if (benefitBasis == "quantity" && (!CampaignQuantity.IsExact(from.Value, quantityPrecision ?? 6)
                || !CampaignQuantity.IsExact(to.Value, quantityPrecision ?? 6))) Invalid();
            if (benefitBasis == "spend" && to.Value > 9007199254740991m) Invalid();
            if (from.Value <= previousTo) Invalid();
            previousTo = to.Value;
            if (tier.Components.Count == 0 && tier.Gifts.Count == 0) Invalid();
            if (tier.Components.Any(c => c.ComponentId == Guid.Empty)) Invalid();
            if (tier.Gifts.Any(g => g.RowId == Guid.Empty)) Invalid();
        }
    }

    /// <summary>Accept only the typed cap column appropriate to the unit; null and zero are distinct.</summary>
    public static bool IsValidBenefitCapShape(BenefitCapInput cap)
    {
        if (cap.Unit == "quantity")
            return cap.CapAmount is null && cap.QuantityPrecision is >= 0 and <= CampaignQuantity.MaximumPrecision
                && (cap.QuantityAmount is null || CampaignQuantity.IsExact(cap.QuantityAmount.Value, cap.QuantityPrecision.Value, allowZero: true));
        return (cap.Unit is "money" or "count" or "points") && cap.CapAmount is not (< 0 or > 9007199254740991L)
            && cap.QuantityAmount is null && cap.QuantityPrecision is null;
    }

    private static bool IsBenefitCapApplicable(BenefitInput benefit, string unit) =>
        benefit.Form == Tiered
            ? unit == "money"
            : benefit.Family switch
            {
                "gift_product" or "gift_bundle" or "gift_choice" => unit == "count",
                "loyalty_points" => unit == "points",
                "set_price" when benefit.SetPriceVariant == "unit" => unit is "money" or "quantity",
                "set_price" when benefit.SetPriceVariant == "bundle" => unit is "money" or "count",
                "percentage_off" or "fixed_amount_off" or "shipping_discount" or "cashback" => unit == "money",
                _ => false
            };

    /// <summary>Publish blockers derived from content against the frozen S11 owner gates.</summary>
    public static IReadOnlyList<string> PublishBlockers(CampaignContractDocument document)
    {
        var blockers = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var b in document.Benefits ?? [])
        {
            if (b.BundleCompositionMode == "choose_n") blockers.Add("GATE-CHOOSE-N");
            if (b.Family == "set_price")
            {
                blockers.Add("GATE-SETPRICE-UNCONVENTIONAL-THRESHOLD");
                if (b.SetPriceVariant == "bundle") blockers.Add("GATE-BUNDLE-CATALOG-CONTRACT");
            }
            if (b.Family is "gift_bundle" || (b.GiftItems ?? []).Any(g => g.RowKind == "bundle")
                || (b.Tiers ?? []).Any(t => (t.Gifts ?? []).Any(g => g.RowKind == "bundle")))
                blockers.Add("GATE-BUNDLE-CATALOG-CONTRACT");
            if (b.Family == "cashback") blockers.Add("GATE-CREDIT-REDEMPTION-RELEASE");
            if (b.Family == "loyalty_points") blockers.Add("GATE-LOYALTY-PROGRAM-FUNDING");
            if (b.Family == "shipping_discount") blockers.Add("GATE-SHIPPING-QUOTE-SCOPE");
        }
        if (NormalizeCouponCode(document.Limits?.CouponCode) is not null) blockers.Add("GATE-COUPON-CODE-POLICY");
        if ((document.FundingPlans ?? []).Any(p => p.Mode == "partner"
            || (p.Allocations ?? []).Any(a => a.PartyType == "partner")))
            blockers.Add("GATE-PARTNER-MASTER-REGISTRY");
        return blockers.ToArray();
    }

    /// <summary>Activation keeps the frozen gift supply/valuation owner gate closed.</summary>
    public static IReadOnlyList<string> ActivationBlockers(CampaignContractDocument document)
    {
        var blockers = new SortedSet<string>(PublishBlockers(document), StringComparer.Ordinal);
        var hasGiftRows = (document.Benefits ?? []).Any(b =>
            (b.GiftItems ?? []).Count > 0 || (b.Tiers ?? []).Any(t => (t.Gifts ?? []).Count > 0));
        if (hasGiftRows) blockers.Add("GATE-GIFT-SUPPLY-VALUATION-CONTRACT");
        return blockers.ToArray();
    }
}
