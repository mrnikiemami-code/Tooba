using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

// Freeze the complete input before invoking a pure repricer. Distinct owner keys,
// scope and normalized invariant claims are prerequisites, not policy defaults.
internal static class CampaignCompositionInputFreeze
{
    internal static bool TryFreeze(CampaignCompositionCandidateSet set, CampaignCompositionAuthorityFacts authority,
        ICampaignCompositionWorkBudget budget, CancellationToken token,
        out CampaignCompositionAuthorityFacts frozen, out CampaignCompositionCandidate[] candidates)
    {
        frozen = authority;
        candidates = [];
        if (authority.Resources is null || set.Candidates is null) return false;
        budget.ChargeWork((long)authority.Resources.Count + set.Candidates.Count);
        budget.ChargePayload(112L * authority.Resources.Count + 128L * set.Candidates.Count);
        var resources = new Dictionary<CampaignCompositionResourceKey, CampaignCompositionResourceAuthority>();
        var lines = new Dictionary<Guid, CampaignCompositionResourceAuthority>();
        var groups = new HashSet<Guid>();
        foreach (var r in authority.Resources)
        {
            token.ThrowIfCancellationRequested();
            if (r is null || !ValidKey(r.Key) || r.Scale is < 0 or > 6 || r.QuantityScaled <= 0
                || string.IsNullOrWhiteSpace(r.ProofReference) || r.ShipmentLineIds is null
                || (r.Key.Kind == CampaignCompositionResourceKind.ShipmentGroup
                    ? r.ShipmentLineIds.Count == 0 : r.ShipmentLineIds.Count != 0)
                || ((r.Key.Kind is CampaignCompositionResourceKind.ShipmentGroup or CampaignCompositionResourceKind.GrantDimension)
                    && (r.Scale != 0 || r.QuantityScaled != 1))
                || r.Key.BundleId.HasValue && r.Scale != 0) return false;
            budget.ChargePayload(4L * r.ProofReference.Length);
            if (!TryIds(r.ShipmentLineIds, budget, token, out var members)) return false;
            var row = r with { ShipmentLineIds = Array.AsReadOnly(members) };
            if (!resources.TryAdd(r.Key, row)) return false;
            if (r.Key.Kind == CampaignCompositionResourceKind.PaidLine && !lines.TryAdd(r.Key.SubjectId, row)) return false;
            if (r.Key.Kind == CampaignCompositionResourceKind.ShipmentGroup && !groups.Add(r.Key.SubjectId)) return false;
        }
        foreach (var r in resources.Values)
        {
            token.ThrowIfCancellationRequested();
            if (r.Key.Kind == CampaignCompositionResourceKind.PaidBundleComponent
                && (!resources.TryGetValue(Parent(r.Key), out var p) || p.QuantityScaled != r.QuantityScaled || p.Scale != r.Scale))
                return false;
            if (r.Key.Kind == CampaignCompositionResourceKind.ShipmentGroup
                && r.ShipmentLineIds.Any(id => !lines.TryGetValue(id, out var l) || l.Key.SellerId != r.Key.SellerId))
                return false;
        }
        ChargeSort(resources.Count, budget);
        frozen = authority with { Resources = Array.AsReadOnly(resources.Values
            .OrderBy(r => OrderKey(r.Key), StringComparer.Ordinal).ToArray()) };

        var frozenCandidates = new List<CampaignCompositionCandidate>(set.Candidates.Count);
        var campaignIds = new HashSet<Guid>();
        var revisionIds = new HashSet<Guid>();
        foreach (var c in set.Candidates)
        {
            token.ThrowIfCancellationRequested();
            if (c is null || c.Id is null || c.Id.CampaignId == Guid.Empty || c.Id.RevisionId == Guid.Empty
                || !campaignIds.Add(c.Id.CampaignId) || !revisionIds.Add(c.Id.RevisionId)
                || c.CommercialRevision <= 0 || c.Currency != authority.Currency || c.SellerPartyId == Guid.Empty
                || !CampaignCanonicalWriter.IsFingerprint(c.TermsFingerprint) || !c.InvariantClaimsComplete
                || c.InvariantClaims is null || c.RequiredGates is null
                || !TryIds(c.BenefitIds, budget, token, out var benefits) || benefits.Length == 0
                || !TryIds(c.MatchedLineIds, budget, token, out var matched) || matched.Length == 0
                || !TryIds(c.AuthorizedPaidSellers, budget, token, out var sellers) || sellers.Length == 0)
                return false;
            var paid = matched.ToHashSet();
            var sellerSet = sellers.ToHashSet();
            var actualSellers = new HashSet<Guid>();
            foreach (var id in matched)
            {
                token.ThrowIfCancellationRequested();
                if (!lines.TryGetValue(id, out var l) || !sellerSet.Contains(l.Key.SellerId)
                    || c.SellerPartyId is Guid owner && owner != l.Key.SellerId) return false;
                actualSellers.Add(l.Key.SellerId);
            }
            if (!actualSellers.SetEquals(sellerSet)) return false;
            budget.ChargeWork(c.InvariantClaims.Count);
            budget.ChargePayload(96L * c.InvariantClaims.Count);
            var claims = new Dictionary<CampaignCompositionResourceKey, List<CampaignCompositionExclusiveSlice>>();
            foreach (var slice in c.InvariantClaims)
            {
                token.ThrowIfCancellationRequested();
                if (slice is null || slice.Key is null || !resources.TryGetValue(slice.Key, out var r)
                    || slice.Scale != r.Scale || slice.OffsetScaled < 0 || slice.QuantityScaled <= 0
                    || slice.OffsetScaled > r.QuantityScaled - slice.QuantityScaled
                    || !sellerSet.Contains(slice.Key.SellerId)) return false;
                if ((slice.Key.Kind is CampaignCompositionResourceKind.PaidLine or CampaignCompositionResourceKind.PaidBundleComponent)
                    && !paid.Contains(slice.Key.SubjectId)) return false;
                if (slice.Key.Kind == CampaignCompositionResourceKind.ShipmentGroup)
                {
                    budget.ChargeWork(r.ShipmentLineIds.Count);
                    if (r.ShipmentLineIds.Any(id => !paid.Contains(id))) return false;
                }
                if (!claims.TryGetValue(slice.Key, out var list)) claims.Add(slice.Key, list = []);
                list.Add(slice);
            }
            // In-campaign claims are a normalized union, not one row per S13 proposal.
            // A bundle component may not be consumed without the exact parent package slice.
            foreach (var pair in claims)
            {
                token.ThrowIfCancellationRequested();
                ChargeSort(pair.Value.Count, budget);
                pair.Value.Sort((a, b) => a.OffsetScaled.CompareTo(b.OffsetScaled));
                long end = 0;
                foreach (var slice in pair.Value)
                {
                    token.ThrowIfCancellationRequested();
                    if (slice.OffsetScaled < end) return false;
                    end = slice.OffsetScaled + slice.QuantityScaled;
                    if (slice.Key.Kind != CampaignCompositionResourceKind.PaidBundleComponent) continue;
                    if (!claims.TryGetValue(Parent(slice.Key), out var parent)) return false;
                    budget.ChargeWork(parent.Count);
                    if (!parent.Any(p => p.OffsetScaled <= slice.OffsetScaled && p.OffsetScaled + p.QuantityScaled >= end))
                        return false;
                }
            }
            ChargeSort(claims.Count, budget);
            ChargeSort(c.RequiredGates.Count, budget);
            var required = new HashSet<string>(StringComparer.Ordinal);
            foreach (var gate in c.RequiredGates)
            {
                token.ThrowIfCancellationRequested();
                if (gate is null) return false;
                budget.ChargePayload(4L * gate.Length);
                required.Add(gate);
            }
            frozenCandidates.Add(c with
            {
                BenefitIds = Array.AsReadOnly(benefits),
                MatchedLineIds = Array.AsReadOnly(matched),
                AuthorizedPaidSellers = Array.AsReadOnly(sellers),
                InvariantClaims = Array.AsReadOnly(claims.OrderBy(p => OrderKey(p.Key), StringComparer.Ordinal)
                    .SelectMany(p => p.Value).ToArray()),
                RequiredGates = Array.AsReadOnly(required.Order(StringComparer.Ordinal).ToArray())
            });
        }
        ChargeSort(frozenCandidates.Count, budget);
        candidates = frozenCandidates.OrderBy(c => c.Id.CampaignId.ToString("N"), StringComparer.Ordinal)
            .ThenBy(c => c.Id.RevisionId.ToString("N"), StringComparer.Ordinal).ToArray();
        return true;
    }

    private static bool TryIds(IReadOnlyList<Guid>? source, ICampaignCompositionWorkBudget budget,
        CancellationToken token, out Guid[] ids)
    {
        ids = [];
        if (source is null) return false;
        ChargeSort(source.Count, budget);
        budget.ChargePayload(16L * source.Count);
        var seen = new HashSet<Guid>();
        foreach (var id in source)
        {
            token.ThrowIfCancellationRequested();
            if (id == Guid.Empty || !seen.Add(id)) return false;
        }
        if (seen.Count != source.Count) return false;
        ids = seen.OrderBy(id => id.ToString("N"), StringComparer.Ordinal).ToArray();
        return true;
    }

    internal static void ChargeSort(int count, ICampaignCompositionWorkBudget budget) =>
        budget.ChargeProduct(count, count <= 1 ? 1 : 2L * (1 + (long)Math.Ceiling(Math.Log2(count))));

    private static CampaignCompositionResourceKey Parent(CampaignCompositionResourceKey component) =>
        component with { Kind = CampaignCompositionResourceKind.PaidLine, ComponentOfferId = null };

    private static bool ValidKey(CampaignCompositionResourceKey? k)
    {
        if (k is null || k.SellerId == Guid.Empty || k.SubjectId == Guid.Empty) return false;
        bool bundle = k.BundleId is Guid id && id != Guid.Empty && k.BundleRevision is > 0;
        bool none = k.BundleId is null && k.BundleRevision is null;
        return k.Kind switch
        {
            CampaignCompositionResourceKind.PaidLine => (bundle || none) && k.ComponentOfferId is null && k.Dimension is null,
            CampaignCompositionResourceKind.PaidBundleComponent => bundle && k.ComponentOfferId is Guid component
                && component != Guid.Empty && k.Dimension is null,
            CampaignCompositionResourceKind.ShipmentGroup => none && k.ComponentOfferId is null && k.Dimension is null,
            CampaignCompositionResourceKind.GrantDimension => none && k.ComponentOfferId is null
                && k.Dimension is { } dimension && Enum.IsDefined(dimension),
            _ => false
        };
    }

    private static string OrderKey(CampaignCompositionResourceKey k) =>
        string.Join("/", ((int)k.Kind).ToString(System.Globalization.CultureInfo.InvariantCulture),
            k.SellerId.ToString("N"), k.SubjectId.ToString("N"), k.BundleId?.ToString("N"),
            k.BundleRevision?.ToString(System.Globalization.CultureInfo.InvariantCulture), k.ComponentOfferId?.ToString("N"),
            k.Dimension is { } d ? ((int)d).ToString(System.Globalization.CultureInfo.InvariantCulture) : null);
}
