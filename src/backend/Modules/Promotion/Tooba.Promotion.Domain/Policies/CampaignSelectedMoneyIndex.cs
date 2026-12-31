using System.Collections;
using System.Collections.ObjectModel;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Immutable, invocation-local paid partition and exact matched original scopes.
/// Construct once before search. No owner read, price re-rounding or calculated award cache.</summary>
internal sealed class CampaignSelectedMoneyIndex
{
    private sealed record LineEntry(int GroupOrder, int LineOrder, CampaignRewardPaidMoneyGroup Group,
        CampaignRewardPaidMoneyLine Line);
    private sealed record ScopeEntry(CampaignCompositionCandidate Candidate, CampaignRewardPaidMoneyBasis Original);

    private readonly Dictionary<Guid, LineEntry> lines;
    private readonly Dictionary<CampaignCompositionCandidateId, ScopeEntry> scopes;
    private readonly Dictionary<Guid, List<CampaignRewardPaidMoneyGroup>> paidOffers;
    internal CampaignSelectedMerchandiseBasis Basis { get; }

    private CampaignSelectedMoneyIndex(CampaignSelectedMerchandiseBasis basis, Dictionary<Guid, LineEntry> lines,
        Dictionary<CampaignCompositionCandidateId, ScopeEntry> scopes, Dictionary<Guid, List<CampaignRewardPaidMoneyGroup>> paidOffers)
    {
        Basis = basis; this.lines = lines; this.scopes = scopes; this.paidOffers = paidOffers;
    }

    internal static CampaignSelectedMoneyIndex? Create(CampaignSelectedMerchandiseBasis basis,
        IReadOnlyList<CampaignCompositionCandidate> candidates, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var lines = new Dictionary<Guid, LineEntry>();
        var offers = new Dictionary<Guid, List<CampaignRewardPaidMoneyGroup>>();
        long original = 0;
        budget.ChargeWork(basis.Money.Groups.Count);
        for (int g = 0; g < basis.Money.Groups.Count; g++)
        {
            token.ThrowIfCancellationRequested();
            var group = basis.Money.Groups[g];
            if (group.Key.Bundle is null && group.Key.OfferId is Guid offer)
            {
                budget.ChargePayload(32);
                if (!offers.TryGetValue(offer, out var list)) offers.Add(offer, list = []);
                list.Add(group);
            }
            budget.ChargeWork(group.Lines.Count);
            budget.ChargePayload(64L * group.Lines.Count);
            for (int l = 0; l < group.Lines.Count; l++)
            {
                token.ThrowIfCancellationRequested();
                var line = group.Lines[l];
                if (!lines.TryAdd(line.LineId, new(g, l, group, line))
                    || !CampaignRewardMath.TryAddMinor(original, line.BaseMinor, out original)) return null;
            }
        }
        if (original != basis.Money.TotalMinor) return null;
        var scopes = new Dictionary<CampaignCompositionCandidateId, ScopeEntry>();
        budget.ChargeWork(candidates.Count); budget.ChargePayload(64L * candidates.Count);
        foreach (var c in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (c is null || c.Id is not { } id || id.CampaignId == Guid.Empty || id.RevisionId == Guid.Empty
                || c.CommercialRevision <= 0 || !CampaignCanonicalWriter.IsFingerprint(c.TermsFingerprint)
                || c.Currency != basis.Money.Currency || c.SellerPartyId == Guid.Empty
                || c.MatchedLineIds is not { Count: > 0 } || c.AuthorizedPaidSellers is not { Count: > 0 })
                return null;
            budget.ChargeWork((long)c.MatchedLineIds.Count + c.AuthorizedPaidSellers.Count);
            budget.ChargePayload(96L * c.MatchedLineIds.Count + 32L * c.AuthorizedPaidSellers.Count);
            var sellers = c.AuthorizedPaidSellers.ToHashSet();
            var matched = new HashSet<Guid>();
            var found = new HashSet<Guid>();
            if (sellers.Count != c.AuthorizedPaidSellers.Count || sellers.Contains(Guid.Empty)) return null;
            var ordered = new List<LineEntry>(c.MatchedLineIds.Count);
            foreach (var line in c.MatchedLineIds)
            {
                token.ThrowIfCancellationRequested();
                if (!matched.Add(line) || !lines.TryGetValue(line, out var entry)
                    || !sellers.Contains(entry.Group.Key.SellerId)
                    || c.SellerPartyId is Guid owner && owner != entry.Group.Key.SellerId) return null;
                found.Add(entry.Group.Key.SellerId);
                ordered.Add(entry);
            }
            if (!found.SetEquals(sellers)) return null;
            CampaignCompositionInputFreeze.ChargeSort(ordered.Count, budget);
            ordered.Sort((a, b) => a.GroupOrder != b.GroupOrder
                ? a.GroupOrder.CompareTo(b.GroupOrder) : a.LineOrder.CompareTo(b.LineOrder));
            var groups = new List<CampaignRewardPaidMoneyGroup>();
            long total = 0;
            for (int first = 0; first < ordered.Count;)
            {
                token.ThrowIfCancellationRequested();
                var entry = ordered[first]; var group = entry.Group;
                var subset = new List<CampaignRewardPaidMoneyLine>();
                long qty = 0, money = 0;
                do
                {
                    token.ThrowIfCancellationRequested();
                    var line = ordered[first++].Line;
                    if (!CampaignRewardMath.TryAddMinor(qty, line.ScaledQuantity, out qty)
                        || !CampaignRewardMath.TryAddMinor(money, line.BaseMinor, out money)) return null;
                    subset.Add(line);
                } while (first < ordered.Count && ordered[first].GroupOrder == entry.GroupOrder);
                if (!CampaignRewardMath.TryExtended(group.Key.UnitMinor, qty, group.Key.QuantityPrecision, out var exact)
                    || !CampaignRewardMath.TryAddMinor(total, money, out total)) return null;
                groups.Add(new(group.Key, qty, exact, money, subset.AsReadOnly(), group.OwnerBaseRounding));
            }
            if (!scopes.TryAdd(c.Id, new(c, new(basis.Money.Currency, total, groups.AsReadOnly())))) return null;
        }
        return new(basis, lines, scopes, offers);
    }

    internal CampaignSelectedMoneyLedger NewLedger() => new(this);

    internal bool TryOriginal(CampaignCompositionCandidate candidate, out CampaignRewardPaidMoneyBasis? original)
    {
        original = null;
        if (!scopes.TryGetValue(candidate.Id, out var scope) || !ReferenceEquals(candidate, scope.Candidate)) return false;
        original = scope.Original;
        return true;
    }

    internal bool MatchesOriginal(CampaignSelectedMerchandiseScope scope) =>
        scopes.TryGetValue(scope.CandidateId, out var entry) && ReferenceEquals(scope.Original, entry.Original)
        && scope.RemainingByLine.Count == entry.Candidate.MatchedLineIds.Count;

    internal bool TryBase(Guid lineId, out long amount)
    {
        amount = 0;
        if (!lines.TryGetValue(lineId, out var row)) return false;
        amount = row.Line.BaseMinor;
        return true;
    }

    // Only directly paid offers are observable here. The owner proof still has to cover
    // paid bundle components and other currency partitions. A lower-bound mismatch cannot pass.
    internal bool TryObserved(Guid offer, Guid? seller, Guid? variant, CampaignRewardQuantityFact? policy,
        ICampaignCompositionWorkBudget budget, CancellationToken token, out decimal quantity)
    {
        quantity = 0;
        if (!paidOffers.TryGetValue(offer, out var groups)) return true;
        budget.ChargeWork(groups.Count);
        foreach (var group in groups)
        {
            token.ThrowIfCancellationRequested();
            if (seller.HasValue && group.Key.SellerId != seller || variant.HasValue && group.Key.VariantId != variant
                || policy is not null && group.Key.QuantityPolicy != policy
                || !CampaignRewardMath.TryQuantityFactor(group.Key.QuantityPrecision, out var factor)) return false;
            try { quantity = checked(quantity + (decimal)group.ScaledQuantity / factor); }
            catch (OverflowException) { return false; }
        }
        return true;
    }

    internal IReadOnlyDictionary<Guid, long> Snapshot(IReadOnlyDictionary<Guid, long> changes) => new BalanceView(lines, changes);

    // A full immutable read view, not a full copied map for every benefit or alternative.
    // It retains only the paid-line index and the final overlay, never candidate scope caches.
    private sealed class BalanceView(Dictionary<Guid, LineEntry> lines, IReadOnlyDictionary<Guid, long> changes)
        : IReadOnlyDictionary<Guid, long>
    {
        public int Count => lines.Count;
        public IEnumerable<Guid> Keys => lines.Keys;
        public IEnumerable<long> Values => Keys.Select(k => this[k]);
        public long this[Guid key] => TryGetValue(key, out var value) ? value : throw new KeyNotFoundException();
        public bool ContainsKey(Guid key) => lines.ContainsKey(key);
        public bool TryGetValue(Guid key, out long value)
        {
            value = 0;
            if (!lines.TryGetValue(key, out var row)) return false;
            value = changes.TryGetValue(key, out var actual) ? actual : row.Line.BaseMinor;
            return true;
        }
        public IEnumerator<KeyValuePair<Guid, long>> GetEnumerator()
        {
            foreach (var key in lines.Keys) yield return new(key, this[key]);
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

/// <summary>Fresh sparse, reversible-by-discard ledger per alternative/pass. Only one successful
/// step changes matched balances; no shared mutable state between search paths or cap replay.</summary>
internal sealed class CampaignSelectedMoneyLedger
{
    private readonly Dictionary<Guid, long> changes = new();
    private bool frozen;
    internal CampaignSelectedMoneyIndex Index { get; }
    internal long RemainingMinor { get; private set; }

    internal CampaignSelectedMoneyLedger(CampaignSelectedMoneyIndex index)
    { Index = index; RemainingMinor = index.Basis.Money.TotalMinor; }

    internal bool TryProject(CampaignCompositionCandidate candidate, ICampaignCompositionWorkBudget budget,
        CancellationToken token, out CampaignSelectedMerchandiseScope? scope)
    {
        token.ThrowIfCancellationRequested();
        scope = null;
        if (!Index.TryOriginal(candidate, out var original) || original is null) return false;
        budget.ChargeWork(candidate.MatchedLineIds.Count); budget.ChargePayload(40L * candidate.MatchedLineIds.Count);
        var remaining = new Dictionary<Guid, long>();
        long total = 0;
        foreach (var g in original.Groups)
            foreach (var l in g.Lines)
            {
                token.ThrowIfCancellationRequested();
                var value = changes.GetValueOrDefault(l.LineId, l.BaseMinor);
                if (!CampaignRewardMath.TryAddMinor(total, value, out total) || value > l.BaseMinor
                    || !remaining.TryAdd(l.LineId, value)) return false;
            }
        scope = new(candidate.Id, Index.Basis.MerchandiseFingerprint, original,
            new ReadOnlyDictionary<Guid, long>(remaining), total);
        return true;
    }

    internal bool TryApply(CampaignSelectedMerchandiseScope scope, IReadOnlyList<CampaignRewardGoodsLine> lines,
        long discount, long post, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (frozen || !Index.MatchesOriginal(scope) || scope.MerchandiseFingerprint != Index.Basis.MerchandiseFingerprint
            || !CampaignSelectedMerchandiseMoneyFence.TryApply(scope, scope.RemainingByLine, lines, discount, post,
                budget, token, out var after, out _) || after is null
            || !CampaignRewardMath.TrySubtractMinor(RemainingMinor, discount, out var total))
            return false;
        // Verify against the live ledger before mutation, not an arbitrary or stale preview.
        budget.ChargeWork(scope.RemainingByLine.Count); budget.ChargePayload(40L * after.Count);
        foreach (var (key, value) in scope.RemainingByLine)
        {
            token.ThrowIfCancellationRequested();
            if (!Index.TryBase(key, out var original) || changes.GetValueOrDefault(key, original) != value) return false;
        }
        foreach (var (key, value) in after)
        {
            token.ThrowIfCancellationRequested();
            if (value != scope.RemainingByLine[key]) changes[key] = value;
        }
        RemainingMinor = total;
        return true;
    }

    internal IReadOnlyDictionary<Guid, long> Freeze()
    {
        frozen = true;
        return Index.Snapshot(new ReadOnlyDictionary<Guid, long>(changes));
    }
}
