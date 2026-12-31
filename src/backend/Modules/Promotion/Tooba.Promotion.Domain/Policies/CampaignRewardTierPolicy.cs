using System.Numerics;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Intermediate, non-admitted tier arithmetic. Inputs must be the approved
/// pre-campaign paid scope; quantity is expressed at the frozen benefit precision.
/// This is not a cart reader, line allocation, gift supply, or financial authorization.</summary>
public static class CampaignRewardTierPolicy
{
    private sealed record Bound(TierInput Tier, long From, long To);
    private sealed record Component(Guid Id, string Kind, CampaignRewardFraction Raw,
        long RoundedMinor, long? ComponentCapMinor, long AfterComponentMinor, long AfterTierMinor);
    private sealed record Reached(Bound Bound, long Covered, long? MoneyCap,
        IReadOnlyList<Component> Components);

    /// <summary>محاسبه پلکانی را فقط با ورودی معتبر انجام می‌دهد.</summary>
    public static bool TryCalculate(BenefitInput benefit, long eligibleBaseMinor,
        long? eligibleQuantityScaled, out CampaignRewardTierCalculation? calculation)
        => TryCalculateSelectedDemand(benefit, eligibleBaseMinor, eligibleQuantityScaled, null, out calculation);

    internal static bool TryCalculateSelectedDemand(BenefitInput benefit, long eligibleBaseMinor,
        long? eligibleQuantityScaled, long? orderCeiling, out CampaignRewardTierCalculation? calculation)
    {
        calculation = null;
        if (orderCeiling is long ceiling && (!CampaignRewardMath.IsMinor(ceiling)
            || !CampaignRewardOrderCapPolicy.IsDivisible(benefit, CampaignRewardCostDimension.Merchandise))) return false;
        if (!CampaignRewardMath.IsMinor(eligibleBaseMinor)
            || !TryCompile(benefit, out var bounds, out var benefitCap)) return false;
        bool quantity = benefit.TierBasis == "quantity";
        if (quantity && (eligibleQuantityScaled is not long q || !CampaignRewardMath.IsMinor(q))
            || !quantity && eligibleQuantityScaled is not null) return false;
        var value = quantity ? eligibleQuantityScaled!.Value : eligibleBaseMinor;
        var reached = new List<Reached>();
        foreach (var row in Select(bounds, benefit.TierMode!, value))
        {
            // Inclusive quantum; for final only the selected tier contributes.
            long covered = Math.Min(value, row.To) - row.From + 1;
            if (!TryCalculateTier(row, benefit.TierMode!, quantity, value,
                eligibleBaseMinor, covered, out var result)) return false;
            reached.Add(result!);
        }

        // First component caps, then aggregate tier caps, then benefit cap and paid basis.
        // Use BigInteger for requested totals, since several authored components may each
        // fit the money bound while their diagnostic sum does not.
        var all = reached.SelectMany(t => t.Components).ToArray();
        BigInteger requested = all.Aggregate(BigInteger.Zero, (sum, c) => sum + c.AfterTierMinor);
        long limit = Math.Min(eligibleBaseMinor, benefitCap ?? eligibleBaseMinor);
        if (orderCeiling is long selectedLimit) limit = Math.Min(limit, selectedLimit);
        long total = (long)BigInteger.Min(requested, limit);
        if (!TryApportion(total, all.Select(c => (c.Id, c.AfterTierMinor)).ToArray(), out var shares))
            return false;

        var tiers = reached.Select(t => new CampaignRewardReachedTier(t.Bound.Tier.TierId,
            t.Bound.From, t.Bound.To, t.Covered, t.MoneyCap,
            Array.AsReadOnly(t.Components.Select(c => new CampaignRewardTierComponent(c.Id, c.Kind, c.Raw,
                c.RoundedMinor, c.ComponentCapMinor, c.AfterComponentMinor, c.AfterTierMinor,
                shares[c.Id])).ToArray()),
            Array.AsReadOnly(t.Bound.Tier.Gifts.OrderBy(g => g.RowId).Select(g =>
                PrepareGift(g, t.Bound.Tier.Caps.SingleOrDefault(c =>
                    c.TargetKind == "gift_row" && c.TierGiftId == g.RowId)?.CapAmount))
                .ToArray()))).ToArray();
        if (!CampaignRewardMath.TrySumMinor(tiers.SelectMany(t => t.Components).Select(c => c.ActualMinor),
            out var verified) || verified != total) return false;
        calculation = new(benefit.BenefitId, benefit.TierBasis!, benefit.TierMode!, benefit.QuantityPrecision,
            value, eligibleBaseMinor, benefitCap, total, Array.AsReadOnly(tiers),
            // Weighted-average quantity is a candidate only. No historical marginal semantics.
            RequiresQuantityAllocationPolicy: quantity && benefit.TierMode == "cumulative");
        return true;
    }

    private static CampaignRewardTierGiftIntent PrepareGift(GiftRowInput gift, long? countCap)
    {
        // A tier promises a complete authored row once. A cap can suppress that row,
        // never truncate its quantity or split a bundle's components.
        if (countCap == 0) return new(gift.RowId, gift.Quantity, gift.RowKind, countCap, 0);
        if (countCap is null) return new(gift.RowId, gift.Quantity, gift.RowKind, null, gift.Quantity);
        if (decimal.Truncate(gift.Quantity) != gift.Quantity)
            return new(gift.RowId, gift.Quantity, gift.RowKind, countCap, null, "TIER_GIFT_COUNT_UNIT_UNPROVED");
        return new(gift.RowId, gift.Quantity, gift.RowKind, countCap, gift.Quantity <= countCap.Value ? gift.Quantity : 0m);
    }

    private static bool TryCompile(BenefitInput benefit, out Bound[] bounds, out long? moneyCap)
    {
        bounds = [];
        moneyCap = null;
        if (benefit.BenefitId == Guid.Empty || benefit.Form != CampaignContractRules.Tiered
            || benefit.Family is not null || benefit.ReceiptMode is not null || benefit.RepeatStep is not null
            || benefit.RepeatCap is not null || benefit.TierBasis is not ("quantity" or "spend") || benefit.TierMode is not ("final" or "cumulative")
            || benefit.TierBasis == "quantity" && benefit.QuantityPrecision is not (>= 0 and <= 6)
            || benefit.TierBasis == "spend" && benefit.QuantityPrecision is not null
            || benefit.Tiers is not { Count: > 0 } || benefit.Caps is null || benefit.Caps.Count > 1
            || benefit.GiftItems is not { Count: 0 } || benefit.SetPriceTargets is not { Count: 0 }
            || benefit.CombinationItems is not { Count: 0 } || benefit.ShippingMethods is not { Count: 0 }
            || benefit.Tiers.Any(t => t is null || t.Components is null || t.Gifts is null || t.Caps is null
                || t.Components.Any(c => c is null) || t.Gifts.Any(g => g is null) || t.Caps.Any(c => c is null)))
            return false;
        if (benefit.Caps.Count == 1)
        {
            var cap = benefit.Caps[0];
            if (cap is null || cap.BenefitId != benefit.BenefitId || cap.Unit != "money"
                || !CampaignContractRules.IsValidBenefitCapShape(cap)) return false;
            moneyCap = cap.CapAmount;
        }
        try { CampaignContractRules.ValidateTiers(benefit.Tiers, benefit.TierBasis, benefit.QuantityPrecision); }
        catch (ContractOperationException) { return false; }

        var ids = new HashSet<Guid> { benefit.BenefitId };
        var compiled = new List<Bound>(benefit.Tiers.Count);
        foreach (var tier in benefit.Tiers)
        {
            if (!ids.Add(tier.TierId) || !TryBounds(tier, benefit.QuantityPrecision, out var from, out var to)
                || !ValidateChildren(tier, ids)) return false;
            compiled.Add(new(tier, from, to));
        }
        bounds = compiled.ToArray(); // Validation requires ordered, disjoint, inclusive bounds.
        return true;
    }

    private static bool TryBounds(TierInput tier, short? precision, out long from, out long to)
    {
        from = to = 0;
        if (tier.Basis == "quantity")
            return tier.SpendFromMinor is null && tier.SpendToMinor is null
                && tier.QuantityFrom is decimal qFrom && tier.QuantityTo is decimal qTo
                && CampaignQuantity.TryToScaled(qFrom, precision!.Value, out from)
                && CampaignQuantity.TryToScaled(qTo, precision.Value, out to);
        if (tier.QuantityFrom is not null || tier.QuantityTo is not null
            || tier.SpendFromMinor is not long sFrom || tier.SpendToMinor is not long sTo
            || !CampaignRewardMath.IsMinor(sFrom) || !CampaignRewardMath.IsMinor(sTo)) return false;
        from = sFrom;
        to = sTo;
        return true;
    }

    private static bool ValidateChildren(TierInput tier, HashSet<Guid> ids)
    {
        bool positive = false;
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in tier.Components)
        {
            if (c.ComponentId == Guid.Empty || !ids.Add(c.ComponentId) || !kinds.Add(c.ComponentKind)) return false;
            if (c.ComponentKind == "percentage" && c.PercentageBps is >= 0 and <= 10000 && c.AmountMinor is null)
                positive |= c.PercentageBps > 0;
            else if (c.ComponentKind == "fixed" && c.PercentageBps is null
                && c.AmountMinor is long amount && amount > 0 && CampaignRewardMath.IsMinor(amount))
                positive = true;
            else return false;
        }

        var gifts = new HashSet<(string Kind, Guid? Offer, Guid? Bundle, long? Revision)>();
        if (tier.Gifts.Count > 20) return false;
        foreach (var gift in tier.Gifts)
        {
            if (gift.RowId == Guid.Empty || !ids.Add(gift.RowId)
                || gift.OfferId is null || gift.OfferId == Guid.Empty
                || gift.RowKind == "offer" && (gift.BundleId is not null || gift.BundleRevision is not null)
                || gift.RowKind == "bundle" && (gift.BundleId is null || gift.BundleId == Guid.Empty
                    || gift.BundleRevision is null or < 1)
                || gift.RowKind is not ("offer" or "bundle")
                || !CampaignQuantity.IsExactAtAnyScale(gift.Quantity, gift.RowKind == "bundle" ? 0 : 6)
                || !gifts.Add((gift.RowKind, gift.RowKind == "offer" ? gift.OfferId : null,
                    gift.BundleId, gift.BundleRevision))) return false;
            positive = true;
        }

        var capTargets = new HashSet<(string Kind, Guid? Component, Guid? Gift)>();
        foreach (var cap in tier.Caps)
        {
            if (cap.CapId == Guid.Empty || !ids.Add(cap.CapId)
                || cap.CapAmount is long n && !CampaignRewardMath.IsMinor(n)
                || !capTargets.Add((cap.TargetKind, cap.ComponentId, cap.TierGiftId))) return false;
            if (cap.TargetKind == "component" && cap.Unit == "money" && cap.TierGiftId is null
                && tier.Components.Any(c => c.ComponentId == cap.ComponentId)) continue;
            if (cap.TargetKind == "gift_row" && cap.Unit == "count" && cap.ComponentId is null
                && tier.Gifts.Any(g => g.RowId == cap.TierGiftId)) continue;
            if (cap.TargetKind == "aggregate" && cap.Unit == "money" && cap.ComponentId is null
                && cap.TierGiftId is null && tier.Components.Count >= 2) continue;
            return false;
        }
        return positive;
    }

    private static IEnumerable<Bound> Select(Bound[] bounds, string mode, long value)
    {
        if (value == 0) yield break;
        if (mode == "cumulative")
        {
            foreach (var row in bounds)
            {
                if (row.From > value) yield break;
                yield return row;
            }
            yield break;
        }
        int lo = 0, hi = bounds.Length - 1;
        while (lo <= hi)
        {
            int mid = lo + (hi - lo) / 2;
            var row = bounds[mid];
            if (value < row.From) hi = mid - 1;
            else if (value > row.To) lo = mid + 1;
            else { yield return row; yield break; }
        }
    }

    private static bool TryCalculateTier(Bound row, string mode, bool quantity, long value,
        long basis, long covered, out Reached? reached)
    {
        reached = null;
        var components = new List<Component>();
        var tier = row.Tier;
        foreach (var c in tier.Components.OrderBy(c => c.ComponentId))
        {
            BigInteger numerator = c.ComponentKind == "fixed" ? c.AmountMinor!.Value
                : mode == "final" ? (BigInteger)basis * c.PercentageBps!.Value
                : quantity ? (BigInteger)basis * covered * c.PercentageBps!.Value
                : (BigInteger)covered * c.PercentageBps!.Value;
            BigInteger denominator = c.ComponentKind == "fixed" ? 1
                : mode == "cumulative" && quantity ? (BigInteger)value * 10000 : 10000;
            if (!CampaignRewardFraction.TryCreate(numerator, denominator, out var raw)
                || !CampaignRewardMath.TryRoundAward(raw, out var rounded)) return false;
            var limit = tier.Caps.SingleOrDefault(cap => cap.TargetKind == "component"
                && cap.ComponentId == c.ComponentId)?.CapAmount;
            long after = Math.Min(rounded, limit ?? rounded);
            components.Add(new(c.ComponentId, c.ComponentKind, raw, rounded, limit, after, after));
        }
        var tierCap = tier.Caps.SingleOrDefault(c => c.TargetKind == "aggregate")?.CapAmount;
        long sum = components.Sum(c => c.AfterComponentMinor); // At most two distinct monetary kinds.
        if (tierCap is long cap && sum > cap)
        {
            if (!TryApportion(cap, components.Select(c => (c.Id, c.AfterComponentMinor)).ToArray(),
                out var shares)) return false;
            components = components.Select(c => c with { AfterTierMinor = shares[c.Id] }).ToList();
        }
        reached = new(row, covered, tierCap, components.AsReadOnly());
        return true;
    }

    private static bool TryApportion(long total, IReadOnlyList<(Guid Id, long Minor)> amounts,
        out IReadOnlyDictionary<Guid, long> shares)
    {
        shares = new Dictionary<Guid, long>();
        var inputs = new List<CampaignRewardAllocationInput>(amounts.Count);
        foreach (var amount in amounts)
        {
            if (!CampaignRewardFraction.TryCreate(amount.Minor, 1, out var weight)) return false;
            inputs.Add(new(amount.Id, amount.Minor, weight));
        }
        if (!CampaignRewardAllocator.TryAllocate(total, inputs, out var allocations)) return false;
        shares = allocations.ToDictionary(a => a.Id, a => a.Minor);
        return true;
    }
}
