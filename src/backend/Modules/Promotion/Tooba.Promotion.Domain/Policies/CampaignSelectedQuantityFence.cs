using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

// Actual native consumption is a contiguous prefix on a homogeneous line.
// Further slices require an explicitly approved and independently reconciled residual scope;
// no proportional monetary base or pruning claim is inferred here.
internal sealed class CampaignSelectedQuantityFence
{
    private readonly Dictionary<Guid, (CampaignRewardPaidGroupKey Group, CampaignRewardPaidMoneyLine Line,
        CampaignCompositionResourceAuthority Resource)> lines;
    private readonly ILookup<CampaignCompositionResourceKey, CampaignCompositionResourceAuthority> components;
    private readonly IReadOnlyDictionary<CampaignCompositionResourceKey, CampaignCompositionResourceAuthority> resources;
    private readonly Dictionary<Guid, long> used = new();

    private CampaignSelectedQuantityFence(Dictionary<Guid, (CampaignRewardPaidGroupKey, CampaignRewardPaidMoneyLine,
        CampaignCompositionResourceAuthority)> lines,
        ILookup<CampaignCompositionResourceKey, CampaignCompositionResourceAuthority> components,
        IReadOnlyDictionary<CampaignCompositionResourceKey, CampaignCompositionResourceAuthority> resources)
    {
        this.lines = lines;
        this.components = components;
        this.resources = resources;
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
        return new(lines, components, resources);
    }

    internal bool IsUntouched(IReadOnlyList<Guid> matched, ICampaignCompositionWorkBudget budget)
    {
        budget.ChargeWork(matched.Count);
        return matched.All(id => lines.ContainsKey(id) && !used.ContainsKey(id));
    }

    internal long Consumed(Guid lineId) => used.GetValueOrDefault(lineId);

    // Keep the exact authority index already built for the ledger: no re-index of
    // the full cart in the commitment writer.
    internal CampaignCompositionResourceAuthority? FindResource(CampaignCompositionResourceKey key) =>
        resources.GetValueOrDefault(key);

    // Only the invocation-local consumed quantities are mutable. The authority
    // index and paid/component maps are immutable after Create.
    internal CampaignSelectedQuantityFence NewLedger() => new(lines, components, resources);
    internal IReadOnlyDictionary<CampaignCompositionResourceKey, CampaignCompositionResourceAuthority> ResourceIndex => resources;

    internal bool TryRecord(IReadOnlyList<CampaignRewardGoodsLine> rows, long discount, bool residualProved,
        ICampaignCompositionWorkBudget budget, CancellationToken token, out IReadOnlyList<CampaignSelectedQuantitySlice> slices)
    => TryRecordCore(rows.Select(r => (r.LineId, r.ConsumedQuantityScaled)), discount != 0, residualProved,
        budget, token, out slices);

    // Gift cost is not discount. Consume only a real positive application, using its exact available native scope.
    internal bool TryRecordGift(CampaignSelectedMerchandiseScope scope, CampaignRewardGiftCalculation calculation,
        bool residualProved, ICampaignCompositionWorkBudget budget, CancellationToken token,
        out IReadOnlyList<CampaignSelectedQuantitySlice> slices)
    {
        slices = [];
        if (calculation.Rows.Count == 0) return true;
        var rows = new Dictionary<Guid, long>();
        foreach (var group in scope.Original.Groups)
            foreach (var line in group.Lines)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                budget.ChargePayload(32);
                if (!lines.TryGetValue(line.LineId, out var entry) || entry.Group != group.Key
                    || line.ScaledQuantity != entry.Line.ScaledQuantity - Consumed(line.LineId)
                    || !rows.TryAdd(line.LineId, line.ScaledQuantity)) return false;
            }
        budget.ChargeWork(calculation.MatchedLineIds.Count);
        if (rows.Count != calculation.MatchedLineIds.Count || !rows.Keys.ToHashSet().SetEquals(calculation.MatchedLineIds))
            return false;
        return TryRecordCore(rows.Select(r => (r.Key, r.Value)), true, residualProved, budget, token, out slices);
    }

    private bool TryRecordCore(IEnumerable<(Guid LineId, long Quantity)> rows, bool hasAward, bool residualProved,
        ICampaignCompositionWorkBudget budget, CancellationToken token, out IReadOnlyList<CampaignSelectedQuantitySlice> slices)
    {
        slices = [];
        if (!hasAward) return true; // zero award never consumes an application
        var pending = new List<CampaignSelectedQuantitySlice>();
        var touched = new Dictionary<Guid, long>();
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            if (row.Quantity == 0) continue;

            var offset = Consumed(row.LineId);
            if (!lines.TryGetValue(row.LineId, out var entry) || offset > 0 && !residualProved
                || row.Quantity < 0 || offset > entry.Line.ScaledQuantity - row.Quantity
                || !touched.TryAdd(row.LineId, offset + row.Quantity)
                || !CampaignRewardMath.TryQuantityFactor(entry.Group.QuantityPrecision, out var factor)
                || !CampaignRewardMath.TryQuantity((decimal)row.Quantity / factor, entry.Group.QuantityPrecision,
                    entry.Group.QuantityPolicy?.Step, entry.Group.Bundle is not null, false, out var checkedQty)
                || checkedQty != row.Quantity) return false;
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
                pending.Add(new(resource.Key, resource.Scale, offset, row.Quantity));
            }
        }
        if (pending.Count == 0) return false;
        foreach (var pair in touched) used[pair.Key] = pair.Value;
        slices = pending.AsReadOnly();
        return true;
    }
}
