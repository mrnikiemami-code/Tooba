using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

// An invariant may be used for pruning only if the actual selected result
// respects it. Deferred families may still fulfill their own invariant, never
// take a slice already consumed by another selected campaign.
internal static class CampaignSelectedMerchandiseInvariantFence
{
    internal static bool Matches(IReadOnlyList<CampaignCompositionCandidate> candidates,
        IReadOnlyList<CampaignSelectedMerchandiseStep> steps, IReadOnlyList<CampaignSelectedBenefitId> deferred,
        ICampaignCompositionWorkBudget budget, CancellationToken token,
        IReadOnlyList<CampaignSelectedGiftStep>? gifts = null,
        IReadOnlyList<CampaignSelectedShippingStep>? shipping = null,
        IReadOnlyList<CampaignSelectedDeferredStep>? deferredGrants = null)
    {
        var deferredCandidates = deferred.Select(d => d.CandidateId).ToHashSet();
        budget.ChargeWork((long)steps.Count + deferred.Count + candidates.Count);
        var actual = new Dictionary<CampaignCompositionResourceKey,
            List<(CampaignCompositionCandidateId Id, CampaignSelectedQuantitySlice Slice)>>();
        var allocations = steps.SelectMany(s => s.QuantitySlices.Select(q => (s.Id, Slice: q)));
        if (gifts is not null)
            allocations = allocations.Concat(gifts.SelectMany(s => s.PaidSlices.Concat(s.GrantSlices).Select(q => (s.Id, Slice: q))));
        if (shipping is not null)
            allocations = allocations.Concat(shipping.SelectMany(s => s.ShipmentSlices.Select(q => (s.Id, Slice: q))));
        if (deferredGrants is not null)
            allocations = allocations.Concat(deferredGrants.SelectMany(s => s.GrantSlices.Select(q => (s.Id, Slice: q))));
        foreach (var (id, slice) in allocations)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                budget.ChargePayload(48);
                if (!actual.TryGetValue(slice.Key, out var rows)) actual.Add(slice.Key, rows = []);
                rows.Add((id.CandidateId, slice));
            }
        foreach (var rows in actual.Values)
        {
            CampaignCompositionInputFreeze.ChargeSort(rows.Count, budget);
            rows.Sort((a, b) => a.Slice.OffsetScaled.CompareTo(b.Slice.OffsetScaled));
            for (int i = 1; i < rows.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                var prior = rows[i - 1].Slice;
                if (prior.Scale != rows[i].Slice.Scale || prior.OffsetScaled + prior.QuantityScaled > rows[i].Slice.OffsetScaled)
                    return false;
            }
        }
        foreach (var candidate in candidates)
            foreach (var claim in candidate.InvariantClaims)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                bool giftGrant = gifts is not null && claim.Key.Kind == CampaignCompositionResourceKind.GrantDimension
                    && claim.Key.Dimension == CampaignPlanDimension.GiftCost;
                bool shipment = shipping is not null && (claim.Key.Kind == CampaignCompositionResourceKind.ShipmentGroup
                    || claim.Key.Kind == CampaignCompositionResourceKind.GrantDimension && claim.Key.Dimension == CampaignPlanDimension.Shipping);
                bool finalGrant = deferredGrants is not null && claim.Key.Kind == CampaignCompositionResourceKind.GrantDimension;
                if (!giftGrant && !shipment && !finalGrant && claim.Key.Kind is not (CampaignCompositionResourceKind.PaidLine or CampaignCompositionResourceKind.PaidBundleComponent))
                    continue; // other grant/shipment claims belong to a later stage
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
                if ((giftGrant || shipment || finalGrant || !deferredCandidates.Contains(candidate.Id)) && cursor < end) return false;
            }
        return true;
    }
}
