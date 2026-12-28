using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

internal enum CampaignCompositionCapacityCheck { Unknown = 0, Exceeds, Fits }

// A stock pool has one exact supplier/Offer key regardless of whether stock is
// consumed by paid, gift or bundle components. Claim bucket keys belong to their owner.
internal sealed class CampaignCompositionCapacityPolicy
{
    private readonly IReadOnlyDictionary<CampaignCompositionCapacityKey, CampaignCompositionCapacityEntry> entries;
    internal CampaignCompositionCapacitySnapshot Snapshot { get; }

    // The index is already frozen and validated. Reuse the exact snapshot instance
    // within one search invocation; a record clone with changed facts is never a cache hit.
    internal bool Matches(CampaignCompositionCapacitySnapshot? snapshot, CampaignCompositionAuthorityFacts authority) =>
        ReferenceEquals(Snapshot, snapshot) && Snapshot.BaselineFingerprint == authority.BaselineFingerprint
        && Snapshot.Currency == authority.Currency;

    internal CampaignCompositionCapacityEntry? Find(CampaignCompositionCapacityKey key) => entries.GetValueOrDefault(key);

    private CampaignCompositionCapacityPolicy(CampaignCompositionCapacitySnapshot snapshot,
        IReadOnlyDictionary<CampaignCompositionCapacityKey, CampaignCompositionCapacityEntry> entries)
    {
        Snapshot = snapshot;
        this.entries = entries;
    }

    internal static CampaignCompositionCapacityPolicy? Freeze(CampaignCompositionCapacitySnapshot? capacity,
        CampaignCompositionAuthorityFacts authority, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        if (capacity is not { Complete: true } || capacity.BaselineFingerprint != authority.BaselineFingerprint
            || capacity.Currency != authority.Currency || capacity.Entries is null) return null;
        budget.ChargeWork(capacity.Entries.Count);
        budget.ChargePayload(80L * capacity.Entries.Count);
        var rows = new Dictionary<CampaignCompositionCapacityKey, CampaignCompositionCapacityEntry>();
        foreach (var entry in capacity.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (entry is null || !ValidKey(entry.Key) || entry.Scale is < 0 or > 6
                || entry.AvailableUnits is not long available || available < 0
                || entry.BaselineDemand is not long baseline || baseline < 0 || baseline > available
                || entry.OwnerVersion is not > 0 || string.IsNullOrWhiteSpace(entry.ProofReference)
                || !rows.TryAdd(entry.Key, entry)) return null;
            budget.ChargePayload(4L * ((long)entry.ProofReference.Length + (entry.Key.BucketKey?.Length ?? 0)));
        }
        CampaignCompositionInputFreeze.ChargeSort(rows.Count, budget);
        return new(capacity with { Entries = Array.AsReadOnly(Sort(rows.Values, e => e.Key).ToArray()) }, rows);
    }

    internal CampaignCompositionCapacityCheck Check(IReadOnlyList<CampaignCompositionAdditionalDemand>? demands,
        ICampaignCompositionWorkBudget budget, CancellationToken token, out IReadOnlyList<CampaignCompositionAdditionalDemand> normalized)
    {
        normalized = [];
        if (demands is null) return CampaignCompositionCapacityCheck.Unknown;
        budget.ChargeWork(demands.Count);
        budget.ChargePayload(64L * demands.Count);
        var totals = new Dictionary<CampaignCompositionCapacityKey, CampaignCompositionAdditionalDemand>();
        foreach (var d in demands)
        {
            token.ThrowIfCancellationRequested();
            if (d is null || d.Key is null || !entries.TryGetValue(d.Key, out var entry)
                || d.Scale != entry.Scale || d.Units <= 0) return CampaignCompositionCapacityCheck.Unknown;
            if (totals.TryGetValue(d.Key, out var previous))
            {
                if (previous.Units > long.MaxValue - d.Units) return CampaignCompositionCapacityCheck.Unknown;
                totals[d.Key] = previous with { Units = previous.Units + d.Units };
            }
            else totals.Add(d.Key, d);
        }
        foreach (var d in totals.Values)
        {
            token.ThrowIfCancellationRequested();
            var entry = entries[d.Key];
            // Never add paid baseline once per campaign; compare the aggregated extra
            // demand to the one residual capacity. All three-way overlaps are checked.
            if (d.Units > entry.AvailableUnits!.Value - entry.BaselineDemand!.Value)
                return CampaignCompositionCapacityCheck.Exceeds;
        }
        CampaignCompositionInputFreeze.ChargeSort(totals.Count, budget);
        normalized = Array.AsReadOnly(Sort(totals.Values, d => d.Key).ToArray());
        return CampaignCompositionCapacityCheck.Fits;
    }

    private static bool ValidKey(CampaignCompositionCapacityKey? key) => key is not null && (key.Kind switch
    {
        CampaignCompositionCapacityKind.OfferSupply => key.SupplierId is Guid supplier && supplier != Guid.Empty
            && key.OfferId is Guid offer && offer != Guid.Empty && key.BucketKey is null,
        CampaignCompositionCapacityKind.ClaimBucket => key.SupplierId is null && key.OfferId is null
            && !string.IsNullOrWhiteSpace(key.BucketKey),
        _ => false
    });

    private static IOrderedEnumerable<T> Sort<T>(IEnumerable<T> rows, Func<T, CampaignCompositionCapacityKey> key) =>
        rows.OrderBy(r => (int)key(r).Kind).ThenBy(r => key(r).SupplierId?.ToString("N"), StringComparer.Ordinal)
            .ThenBy(r => key(r).OfferId?.ToString("N"), StringComparer.Ordinal)
            .ThenBy(r => key(r).BucketKey, StringComparer.Ordinal);
}
