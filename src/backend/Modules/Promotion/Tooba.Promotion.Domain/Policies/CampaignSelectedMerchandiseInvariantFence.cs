using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

// An invariant may be used for pruning only if the actual selected result
// respects it. Deferred families may still fulfill their own invariant, never
// take a slice already consumed by another selected campaign.
internal static class CampaignSelectedMerchandiseInvariantFence
{
    internal static bool Matches(IReadOnlyList<CampaignCompositionCandidate> candidates,
        IReadOnlyList<CampaignSelectedMerchandiseStep> steps, IReadOnlyList<CampaignSelectedBenefitId> deferred,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var deferredCandidates = deferred.Select(d => d.CandidateId).ToHashSet();
        budget.ChargeWork((long)steps.Count + deferred.Count + candidates.Count);
        var actual = new Dictionary<CampaignCompositionResourceKey,
            List<(CampaignCompositionCandidateId Id, CampaignSelectedQuantitySlice Slice)>>();
        foreach (var step in steps)
            foreach (var slice in step.QuantitySlices)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                budget.ChargePayload(48);
                if (!actual.TryGetValue(slice.Key, out var rows)) actual.Add(slice.Key, rows = []);
                rows.Add((step.Id.CandidateId, slice));
            }
        foreach (var rows in actual.Values)
        {
            CampaignCompositionInputFreeze.ChargeSort(rows.Count, budget);
            rows.Sort((a, b) => a.Slice.OffsetScaled.CompareTo(b.Slice.OffsetScaled));
        }
        foreach (var candidate in candidates)
            foreach (var claim in candidate.InvariantClaims)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                if (claim.Key.Kind is not (CampaignCompositionResourceKind.PaidLine or CampaignCompositionResourceKind.PaidBundleComponent))
                    continue; // shipment/grant claims belong to a later stage
                var cursor = claim.OffsetScaled;
                var end = cursor + claim.QuantityScaled; // validated by input freeze
                if (actual.TryGetValue(claim.Key, out var slices))
                    foreach (var (id, slice) in slices)
                    {
                        token.ThrowIfCancellationRequested();
                        budget.ChargeWork(1);
                        long sliceEnd = slice.OffsetScaled + slice.QuantityScaled;
                        if (slice.OffsetScaled >= end) break;
                        if (sliceEnd <= claim.OffsetScaled) continue;
                        if (slice.Scale != claim.Scale || id != candidate.Id) return false;
                        if (slice.OffsetScaled <= cursor && sliceEnd > cursor) cursor = sliceEnd;
                    }
                if (!deferredCandidates.Contains(candidate.Id) && cursor < end) return false;
            }
        return true;
    }
}
