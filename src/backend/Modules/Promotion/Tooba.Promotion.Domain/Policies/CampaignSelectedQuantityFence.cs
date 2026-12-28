using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

// Actual native quantity is assigned only on a previously untouched homogeneous
// paid line. It is never an invariant/pruning claim. Once used, a residual
// quantity-aware policy must prove any further application, even a disjoint prefix.
internal sealed class CampaignSelectedQuantityFence
{
    private readonly Dictionary<Guid, (CampaignRewardPaidGroupKey Group, CampaignRewardPaidMoneyLine Line,
        CampaignCompositionResourceAuthority Resource)> lines;
    private readonly ILookup<CampaignCompositionResourceKey, CampaignCompositionResourceAuthority> components;
    private readonly HashSet<Guid> used = new();

    private CampaignSelectedQuantityFence(Dictionary<Guid, (CampaignRewardPaidGroupKey, CampaignRewardPaidMoneyLine,
        CampaignCompositionResourceAuthority)> lines,
        ILookup<CampaignCompositionResourceKey, CampaignCompositionResourceAuthority> components)
    {
        this.lines = lines;
        this.components = components;
    }

    internal static CampaignSelectedQuantityFence? Create(CampaignSelectedMerchandiseBasis basis,
        CampaignCompositionAuthorityFacts authority, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        budget.ChargeWork(authority.Resources.Count);
        budget.ChargePayload(64L * authority.Resources.Count);
        var resources = authority.Resources.ToDictionary(r => r.Key);
        var components = authority.Resources.Where(r => r.Key.Kind == CampaignCompositionResourceKind.PaidBundleComponent)
            .ToLookup(r => r.Key with { Kind = CampaignCompositionResourceKind.PaidLine, ComponentOfferId = null });
        var lines = new Dictionary<Guid, (CampaignRewardPaidGroupKey, CampaignRewardPaidMoneyLine, CampaignCompositionResourceAuthority)>();
        foreach (var group in basis.Money.Groups)
            foreach (var line in group.Lines)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                budget.ChargePayload(64);
                var k = group.Key;
                var key = new CampaignCompositionResourceKey(CampaignCompositionResourceKind.PaidLine, k.SellerId,
                    line.LineId, k.Bundle?.BundleId, k.Bundle?.BundleRevision);
                if (!resources.TryGetValue(key, out var resource) || resource.Scale != k.QuantityPrecision
                    || resource.QuantityScaled != line.ScaledQuantity || !lines.TryAdd(line.LineId, (k, line, resource)))
                    return null;
                // Whole package consumption also covers each proved component of that exact parent.
                // No independent stock demand is created for already paid components.
                if (k.Bundle is not null && !components[key].Any()) return null;
            }
        if (authority.Resources.Count(r => r.Key.Kind == CampaignCompositionResourceKind.PaidLine) != lines.Count) return null;
        return new(lines, components);
    }

    internal bool IsUntouched(IReadOnlyList<Guid> matched, ICampaignCompositionWorkBudget budget)
    {
        budget.ChargeWork(matched.Count);
        return matched.All(id => lines.ContainsKey(id) && !used.Contains(id));
    }

    internal bool TryRecord(IReadOnlyList<CampaignRewardGoodsLine> rows, long discount,
        ICampaignCompositionWorkBudget budget, CancellationToken token, out IReadOnlyList<CampaignSelectedQuantitySlice> slices)
    {
        slices = [];
        if (discount == 0) return true; // zero award never consumes an application
        var pending = new List<CampaignSelectedQuantitySlice>();
        var touched = new HashSet<Guid>();
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            if (row.ConsumedQuantityScaled == 0) continue;
            if (!lines.TryGetValue(row.LineId, out var entry) || used.Contains(row.LineId) || !touched.Add(row.LineId)
                || row.ConsumedQuantityScaled < 0 || row.ConsumedQuantityScaled > entry.Line.ScaledQuantity
                || !CampaignRewardMath.TryQuantityFactor(entry.Group.QuantityPrecision, out var factor)
                || !CampaignRewardMath.TryQuantity((decimal)row.ConsumedQuantityScaled / factor, entry.Group.QuantityPrecision,
                    entry.Group.QuantityPolicy?.Step, entry.Group.Bundle is not null, false, out var checkedQty)
                || checkedQty != row.ConsumedQuantityScaled) return false;
            Add(entry.Resource);
            foreach (var component in components[entry.Resource.Key])
            {
                token.ThrowIfCancellationRequested();
                if (component.Scale != entry.Resource.Scale || component.QuantityScaled != entry.Resource.QuantityScaled)
                    return false;
                Add(component);
            }

            void Add(CampaignCompositionResourceAuthority resource)
            {
                budget.ChargeWork(1);
                budget.ChargePayload(96);
                pending.Add(new(resource.Key, resource.Scale, 0, row.ConsumedQuantityScaled));
            }
        }
        if (pending.Count == 0) return false;
        used.UnionWith(touched);
        slices = pending.AsReadOnly();
        return true;
    }
}
