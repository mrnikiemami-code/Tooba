using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>One verified S12 matched scope with its S13 accounting basis. Never expands Items.
/// The optional S14 remaining map must cover exactly these matched lines.</summary>
internal sealed class CampaignRewardGoodsScope
{
    internal sealed record Line(CampaignRewardPaidMoneyLine Paid, long Remaining);
    internal sealed record Group(CampaignRewardPaidMoneyGroup Paid, long Remaining, IReadOnlyList<Line> Lines)
    {
        // Identical economic identity only: represent the canonical group portion using
        // actual accounting capacity first. Exact comparison, no profitable Offer selection.
        // For composed residuals keep the established line order (S14 owns that policy).
        internal IReadOnlyList<Line> ConsumptionLines()
        {
            if (Remaining != Paid.BaseMinor || Lines.Count < 2) return Lines;
            var ordered = Lines.ToArray();
            Array.Sort(ordered, (a, b) =>
            {
                var order = ((Int128)b.Remaining * a.Paid.ScaledQuantity)
                    .CompareTo((Int128)a.Remaining * b.Paid.ScaledQuantity);
                return order != 0 ? order : a.Paid.LineId.CompareTo(b.Paid.LineId);
            });
            return ordered;
        }
    }

    internal CampaignRewardCurrency Currency { get; }
    internal long OriginalBase { get; }
    internal long Remaining { get; }
    internal IReadOnlyList<Group> Groups { get; }

    private CampaignRewardGoodsScope(CampaignRewardCurrency currency, long originalBase,
        long remaining, IReadOnlyList<Group> groups)
    {
        Currency = currency;
        OriginalBase = originalBase;
        Remaining = remaining;
        Groups = groups;
    }

    internal static bool TryCreate(CampaignRewardPaidMoneyBasis basis, IReadOnlyCollection<Guid> matchedIds,
        Guid? sellerId, IReadOnlyDictionary<Guid, long>? remaining,
        out CampaignRewardGoodsScope? scope)
    {
        scope = null;
        if (!basis.Currency.IsValid || !CampaignRewardMath.IsMinor(basis.TotalMinor)
            || sellerId == Guid.Empty || matchedIds.Count == 0
            || matchedIds.Any(id => id == Guid.Empty)) return false;
        var expected = matchedIds.ToHashSet();
        if (expected.Count != matchedIds.Count || remaining is not null && remaining.Count != expected.Count)
            return false;

        var seen = new HashSet<Guid>();
        var prices = new HashSet<Guid>();
        var groups = new List<Group>(basis.Groups.Count);
        long total = 0;
        long totalRemaining = 0;
        foreach (var group in basis.Groups)
        {
            var key = group.Key;
            bool bundle = key.Bundle is not null;
            if (key.SellerId == Guid.Empty || sellerId is Guid seller && key.SellerId != seller
                || key.Price.PriceId == Guid.Empty || !prices.Add(key.Price.PriceId)
                || key.Price.Currency != basis.Currency.Code
                || !CampaignRewardMath.IsMinor(key.UnitMinor)
                || !CampaignRewardMath.IsMinor(group.BaseMinor)
                || !CampaignRewardMath.TryQuantityFactor(key.QuantityPrecision, out var factor)
                || group.ScaledQuantity <= 0 || !CampaignRewardMath.IsMinor(group.ScaledQuantity)
                || group.Lines.Count == 0) return false;
            if (bundle)
            {
                if (key.Bundle!.BundleId == Guid.Empty || key.Bundle.BundleRevision <= 0
                    || key.OfferId is not null || key.VariantId is not null || key.ProductId is not null
                    || key.QuantityPolicy is not null || key.QuantityPrecision != 0
                    || string.IsNullOrWhiteSpace(key.CompositionFingerprint)) return false;
            }
            else if (key.OfferId is null || key.OfferId == Guid.Empty || key.VariantId is null
                || key.VariantId == Guid.Empty || key.ProductId is null || key.ProductId == Guid.Empty
                || key.QuantityPolicy is not { } policy || policy.UnitOfMeasureId == Guid.Empty
                || policy.DecimalPlaces != key.QuantityPrecision || !Enum.IsDefined(policy.RoundingMode))
                return false;

            if (!CampaignRewardMath.TryExtended(key.UnitMinor, group.ScaledQuantity, key.QuantityPrecision, out var exact)
                || exact != group.ExactMinor) return false;
            long qty = 0;
            long baseMinor = 0;
            long capacity = 0;
            var lines = new List<Line>(group.Lines.Count);
            foreach (var line in group.Lines)
            {
                if (!expected.Contains(line.LineId) || !seen.Add(line.LineId)
                    || !CampaignRewardMath.TryQuantity((decimal)line.ScaledQuantity / factor, key.QuantityPrecision,
                        key.QuantityPolicy?.Step, bundle, false, out var checkedQty)
                    || checkedQty != line.ScaledQuantity
                    || !CampaignRewardMath.TryExtended(key.UnitMinor, line.ScaledQuantity, key.QuantityPrecision,
                        out var lineExact) || lineExact != line.ExactMinor
                    || !CampaignRewardMath.TryAddMinor(qty, line.ScaledQuantity, out var summedQty)
                    || !CampaignRewardMath.TryAddMinor(baseMinor, line.BaseMinor, out var summedBase))
                    return false;
                var current = line.BaseMinor;
                if (remaining is not null && (!remaining.TryGetValue(line.LineId, out current)
                    || !CampaignRewardMath.IsMinor(current) || current > line.BaseMinor)) return false;
                if (!CampaignRewardMath.TryAddMinor(capacity, current, out var summedRemaining)) return false;
                qty = summedQty;
                baseMinor = summedBase;
                capacity = summedRemaining;
                lines.Add(new(line, current));
            }
            if (qty != group.ScaledQuantity || baseMinor != group.BaseMinor
                || !CampaignRewardMath.TryAddMinor(total, baseMinor, out var nextTotal)
                || !CampaignRewardMath.TryAddMinor(totalRemaining, capacity, out var nextRemaining)) return false;
            total = nextTotal;
            totalRemaining = nextRemaining;
            groups.Add(new(group, capacity, Array.AsReadOnly(lines.OrderBy(l => l.Paid.LineId).ToArray())));
        }
        if (total != basis.TotalMinor || !seen.SetEquals(expected)) return false;
        scope = new(basis.Currency, total, totalRemaining,
            Array.AsReadOnly(groups.OrderBy(g => g.Paid.Key.Price.PriceId).ToArray()));
        return true;
    }

    // A bundle unit is a whole priced pack. Do not treat packs and physical Offer UOMs
    // as interchangeable, or silently convert different physical units.
    internal bool HasComparableUnits(bool allowBundles)
    {
        if (Groups.All(g => g.Paid.Key.Bundle is not null)) return allowBundles;
        return Groups.All(g => g.Paid.Key.Bundle is null)
            && Groups.Select(g => g.Paid.Key.QuantityPolicy!.UnitOfMeasureId).Distinct().Count() == 1;
    }
}
