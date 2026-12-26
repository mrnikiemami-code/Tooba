using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>
/// Canonical lowercase SHA-256 of the material contract terms. Surrogate row identities and
/// presentation-only fields (locale, timestamps, ordering counters) never change the digest.
/// </summary>
public static class CampaignContractFingerprint
{
    /// <summary>Computes the canonical lowercase SHA-256 material-terms fingerprint. The optional
    /// semantic comparison requires an independently proved semantic scope material; never use it
    /// to validate historical consent or substitute for the original frozen fingerprint.</summary>
    public static string Compute(string scopeMaterial, CampaignContractRevision revision,
        IReadOnlyList<CampaignBenefit> benefits,
        IReadOnlyList<CampaignBenefitGiftItem> giftItems,
        IReadOnlyList<CampaignBenefitSetPriceTarget> setPriceTargets,
        IReadOnlyList<CampaignBenefitCombinationItem> comboItems,
        IReadOnlyList<CampaignBenefitShippingMethod> shippingMethods,
        IReadOnlyList<CampaignBenefitTier> tiers,
        IReadOnlyList<CampaignBenefitTierComponent> tierComponents,
        IReadOnlyList<CampaignBenefitTierGift> tierGifts,
        IReadOnlyList<CampaignFundingPlan> plans,
        IReadOnlyList<CampaignFundingAllocation> allocations,
        IReadOnlyList<CampaignGiftValuation> valuations,
        CampaignLimits? limits,
        IReadOnlyList<CampaignBenefitCap> benefitCaps,
        IReadOnlyList<CampaignTierCap> tierCaps,
        IReadOnlyList<CampaignFunderLimit> funderLimits, bool semanticComparison = false)
    {
        var b = new StringBuilder();
        if (semanticComparison) b.Append("terms-semantic-v1|");
        b.Append("h|").Append(revision.CampaignId.ToString("D")).Append('|').Append(semanticComparison ? "-" : revision.Name).Append('|')
            .Append(revision.SellerPartyId?.ToString("D") ?? "-").Append('|').Append(revision.Market ?? "-")
            .Append('|').Append(revision.Currency).Append('|').Append(revision.EffectiveFrom.UtcTicks)
            .Append('|').Append(revision.EffectiveTo?.UtcTicks.ToString(CultureInfo.InvariantCulture) ?? "-")
            .Append('|').Append(revision.ParticipationDeadline?.UtcTicks.ToString(CultureInfo.InvariantCulture) ?? "-")
            .Append('|');
        // Profile rows were added after revisions were already frozen; emitting them only when set keeps
        // every previously persisted fingerprint verifiable.
        if ((!semanticComparison && (revision.LocalizedNamesJson is not null || revision.Description is not null))
            || revision.CombinableWithCampaigns)
            b.Append("p=").Append(semanticComparison ? "-" : revision.LocalizedNamesJson ?? "-").Append('|')
                .Append(semanticComparison ? "-" : revision.Description ?? "-").Append('|')
                .Append(revision.CombinableWithCampaigns ? "1" : "0").Append('|');
        // Emitted only when enabled so every historical fingerprint with the flag off stays byte-stable.
        if (revision.AllowSellerGiftReplacement)
            b.Append("gfr1|1\n");
        b.Append("scope=").Append(scopeMaterial).Append('\n');

        var orderedBenefits = benefits.OrderBy(x => x.BenefitOrder).ToArray();
        var benefitKey = orderedBenefits.Select((x, i) => (x.BenefitId, i)).ToDictionary(x => x.BenefitId, x => x.i);
        var orderedTiers = tiers.OrderBy(x => benefitKey[x.BenefitId]).ThenBy(x => x.TierOrder).ToArray();
        var tierKey = orderedTiers.Select((x, i) => (x.TierId, i)).ToDictionary(x => x.TierId, x => x.i);
        var orderedComponents = tierComponents.OrderBy(x => tierKey[x.TierId]).ThenBy(x => x.ComponentOrder).ToArray();
        var componentKey = orderedComponents.Select((x, i) => (x.ComponentId, i)).ToDictionary(x => x.ComponentId, x => x.i);
        var orderedTierGifts = tierGifts.OrderBy(x => tierKey[x.TierId]).ThenBy(x => x.GiftOrder).ToArray();
        var tierGiftKey = orderedTierGifts.Select((x, i) => (x.TierGiftId, i)).ToDictionary(x => x.TierGiftId, x => x.i);

        foreach (var benefit in orderedBenefits)
        {
            var bid = benefit.BenefitId;
            var benefitGiftOrdinal = giftItems.Where(x => x.BenefitId == bid)
                .OrderBy(x => x.RowOrder).Select((x, i) => (x.GiftItemId, i))
                .ToDictionary(x => x.GiftItemId, x => x.i);
            b.Append("b|").Append(Fields(benefit.BenefitOrder, benefit.Form,
                benefit.Family, benefit.TierBasis, benefit.TierMode, benefit.QuantityPrecision, benefit.ReceiptMode,
                benefit.RepeatStep, benefit.RepeatCap, benefit.PercentageBps, benefit.AmountMinor, benefit.FixedMode,
                benefit.SetPriceVariant, benefit.BundleId, benefit.BundleRevision, benefit.BundleCompositionMode,
                benefit.ChooseNCount, benefit.BundlePriceMinor, benefit.ChooseCount, benefit.ShippingDiscountKind,
                benefit.ShippingMethodScope, benefit.ShippingPercentageBps, benefit.ShippingAmountMinor,
                benefit.CreditVersion, benefit.CreditKind, benefit.CreditPercentageBps, benefit.CreditAmountMinor,
                benefit.CreditExpiryKind, benefit.CreditExpiryDays, benefit.LoyaltyVersion, benefit.LoyaltyAwardMode,
                benefit.LoyaltyFixedPoints, benefit.LoyaltyIncrementMinor, benefit.LoyaltyPointsPerIncrement)).Append('\n');
            AppendSorted(b, "g", giftItems.Where(x => x.BenefitId == bid)
                .Select(x => $"{x.RowKind}:{x.OfferId?.ToString("D") ?? "-"}:{x.BundleId?.ToString("D") ?? "-"}:{x.BundleRevision?.ToString(CultureInfo.InvariantCulture) ?? "-"}:{N(x.Quantity)}"));
            // Preserve historical fingerprint bytes for benefits without an Items matrix.
            if (benefit.SetPriceScopeMode is not null)
                b.Append("spm1|").Append(Fields(benefit.SetPriceScopeMode, semanticComparison ? null : benefit.SetPriceScopeBinding)).Append('\n');
            AppendSorted(b, "sp", setPriceTargets.Where(x => x.BenefitId == bid)
                .Select(x => x.TargetKind == "bundle"
                    ? $"bundle:{x.BundleId:D}:{x.BundleRevision}:{x.SpecialPriceMinor}:{x.Currency}"
                    : $"{x.OfferId:D}:{x.SpecialPriceMinor}:{x.Currency}"));
            AppendSorted(b, "ci", comboItems.Where(x => x.BenefitId == bid)
                .Select(x => $"{x.ProductId:D}:{x.RequiredQuantity}"));
            AppendSorted(b, "sm", shippingMethods.Where(x => x.BenefitId == bid).Select(x => x.MethodCode));
            AppendSorted(b, "bc", benefitCaps.Where(x => x.BenefitId == bid && x.Unit != "quantity")
                .Select(x => $"{x.Unit}:{x.CapAmount?.ToString(CultureInfo.InvariantCulture) ?? "-"}"));
            // New typed cap material is bound without altering old fingerprint bytes.
            var physicalCaps = benefitCaps.Where(x => x.BenefitId == bid && x.Unit == "quantity").ToArray();
            if (physicalCaps.Length > 0)
                AppendSorted(b, "bq1", physicalCaps.Select(x => $"{x.QuantityPrecision}:{(x.QuantityAmount is { } amount ? CampaignQuantity.ExactText(amount) : "-")}"));
            AppendSorted(b, "gv", valuations.Where(x => x.BenefitId == bid).Select(x =>
                String.Join(':', x.Status, x.Authority ?? "-", x.AuthorityPartyId?.ToString("D") ?? "-",
                    x.ValuationBasis ?? "-", x.AmountMinor?.ToString(CultureInfo.InvariantCulture) ?? "-",
                    x.Currency ?? "-", x.ValidityDays?.ToString(CultureInfo.InvariantCulture) ?? "-",
                    x.AgreementRef ?? "-", x.ApprovedAt?.UtcTicks.ToString(CultureInfo.InvariantCulture) ?? "-",
                    x.ApprovedByPartyId?.ToString("D") ?? "-",
                    x.GiftItemId is { } gi ? "i" + benefitGiftOrdinal.GetValueOrDefault(gi, -1)
                        : "t" + (x.TierGiftId is { } tg ? tierGiftKey.GetValueOrDefault(tg, -1) : -1))));
        }

        foreach (var tier in orderedTiers)
        {
            b.Append("t|").Append(Fields(benefitKey[tier.BenefitId], tier.Basis, tier.TierOrder, tier.QuantityFrom, tier.QuantityTo,
                tier.SpendFromMinor, tier.SpendToMinor)).Append('\n');
            var tid = tier.TierId;
            AppendSorted(b, "c", tierComponents.Where(x => x.TierId == tid)
                .Select(x => $"{x.ComponentKind}:{x.PercentageBps?.ToString(CultureInfo.InvariantCulture) ?? "-"}:{x.AmountMinor?.ToString(CultureInfo.InvariantCulture) ?? "-"}"));
            AppendSorted(b, "tg", tierGifts.Where(x => x.TierId == tid)
                .Select(x => $"{x.RowKind}:{x.OfferId?.ToString("D") ?? "-"}:{x.BundleId?.ToString("D") ?? "-"}:{x.BundleRevision?.ToString(CultureInfo.InvariantCulture) ?? "-"}:{N(x.Quantity)}"));
            AppendSorted(b, "tc", tierCaps.Where(x => x.TierId == tid).Select(x =>
                $"{x.TargetKind}:{x.Unit}:{x.CapAmount?.ToString(CultureInfo.InvariantCulture) ?? "-"}:"
                + (x.ComponentId is { } cid ? componentKey.GetValueOrDefault(cid, -1).ToString(CultureInfo.InvariantCulture) : "-")
                + ":" + (x.TierGiftId is { } gid ? tierGiftKey.GetValueOrDefault(gid, -1).ToString(CultureInfo.InvariantCulture) : "-")));
        }

        foreach (var plan in plans.OrderBy(x => x.PlanScope == "campaign_default" ? -1 : benefitKey.GetValueOrDefault(x.BenefitId ?? Guid.Empty)))
        {
            b.Append("fp|").Append(plan.PlanScope).Append('|')
                .Append(plan.BenefitId is { } pb ? benefitKey.GetValueOrDefault(pb).ToString(CultureInfo.InvariantCulture) : "-")
                .Append('|').Append(plan.Mode).Append('\n');
            AppendSorted(b, "fa", allocations.Where(x => x.PlanId == plan.PlanId)
                .Select(x => $"{x.PartyType}:{x.PartyId?.ToString("D") ?? "-"}:{x.ShareBps?.ToString(CultureInfo.InvariantCulture) ?? "-"}"));
        }

        if (limits is not null)
            b.Append("lm|").Append(Fields(limits.LimitsVersion, limits.BudgetMode, limits.BudgetCapMinor,
                limits.MaxCampaignOrders, limits.MaxUsesPerCustomer, limits.PerCustomerPeriod,
                limits.MaxMonetaryPerOrderMinor, limits.ClaimPolicy, limits.CouponCode)).Append('\n');
        AppendSorted(b, "fl", funderLimits.Select(x =>
            $"{x.FunderKind}:{x.PartyId?.ToString("D") ?? "-"}:{x.CapMinor?.ToString(CultureInfo.InvariantCulture) ?? "-"}"));

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(b.ToString()))).ToLowerInvariant();
    }

    private static void AppendSorted(StringBuilder b, string prefix, IEnumerable<string> rows)
    {
        var list = rows.OrderBy(x => x, StringComparer.Ordinal).ToArray();
        if (list.Length == 0) return;
        b.Append(prefix).Append('|').AppendJoin(';', list).Append('\n');
    }

    private static string Fields(params object?[] values) =>
        string.Join('|', values.Select(v => v switch
        {
            null => "-",
            decimal d => N(d),
            DateTimeOffset t => t.UtcTicks.ToString(CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture) ?? "-",
            _ => v.ToString() ?? "-",
        }));

    private static string N(decimal value) =>
        value.ToString("0.############################", CultureInfo.InvariantCulture);
}
