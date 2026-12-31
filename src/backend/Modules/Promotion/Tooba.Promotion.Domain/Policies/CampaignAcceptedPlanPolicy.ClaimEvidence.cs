using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Pure acceptance and revalidation boundary for the owning Promotion module.</summary>
public static partial class CampaignAcceptedPlanPolicy
{
    // The digest already commits these facts. Freeze only the material needed by the actual
    // selected claim after the accepted-plan verification, not once per candidate/alternative.
    private static CampaignAcceptedClaimEvidence FreezeClaimEvidence(CampaignSelectedPlanMaterialReceipt winner,
        CampaignCompositionAuthorityFacts authority, CampaignSelectedCompositionEvidence evidence,
        IEnumerable<CampaignAcceptedReversal> reversals, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        Need(winner.CandidateIds.Count == 1);
        var selected = winner.CandidateIds[0];
        var cost = winner.Calculation.Calculation;
        var deferred = cost.Calculation;
        var shipping = deferred.ShippingPhase;
        var gifts = shipping.GiftPhase;
        var keys = new HashSet<CampaignCompositionResourceKey>();
        void Add(IReadOnlyList<CampaignSelectedQuantitySlice> slices)
        {
            budget.ChargeWork(slices.Count);
            foreach (var slice in slices)
            {
                token.ThrowIfCancellationRequested();
                keys.Add(slice.Key);
            }
        }
        foreach (var step in gifts.Merchandise.Steps) Add(step.QuantitySlices);
        foreach (var step in gifts.Gifts) { Add(step.PaidSlices); Add(step.GrantSlices); }
        foreach (var step in shipping.Shipping) Add(step.ShipmentSlices);
        foreach (var step in deferred.Deferred) Add(step.GrantSlices);
        budget.ChargeWork(authority.Resources.Count);
        var resources = new List<CampaignCompositionResourceAuthority>();
        foreach (var resource in authority.Resources)
        {
            token.ThrowIfCancellationRequested();
            if (!keys.Remove(resource.Key)) continue;
            budget.ChargePayload(64L + 4L * resource.ProofReference.Length + 16L * resource.ShipmentLineIds.Count);
            resources.Add(resource with { ShipmentLineIds = Array.AsReadOnly(resource.ShipmentLineIds.ToArray()) });
        }
        Need(keys.Count == 0);
        var supply = new Dictionary<Guid, CampaignRewardGiftSupply>();
        budget.ChargeWork(evidence.Gifts.Count);
        foreach (var owner in evidence.Gifts)
        {
            token.ThrowIfCancellationRequested();
            if (owner.Id != selected) continue;
            var rows = owner.Facts.GiftSupply ?? [];
            budget.ChargeWork(rows.Count);
            foreach (var row in rows) Need(supply.TryAdd(row.EffectiveCommitmentId, row));
        }
        var owners = new List<CampaignAcceptedGiftFulfillment>();
        var seen = new HashSet<(Guid, Guid)>();
        foreach (var step in gifts.Gifts)
        {
            token.ThrowIfCancellationRequested();
            Need(step.Id.CandidateId == selected);
            budget.ChargeWork(step.Recalculation.Calculation.Rows.Count);
            foreach (var row in step.Recalculation.Calculation.Rows)
            {
                Need(supply.TryGetValue(row.EffectiveCommitmentId, out var proof)
                    && proof.Components.Count == row.Components.Count);
                budget.ChargeWork(proof.Components.Count);
                var components = proof.Components.ToDictionary(c => c.Offer.OfferId);
                foreach (var component in row.Components)
                {
                    token.ThrowIfCancellationRequested();
                    Need(components.TryGetValue(component.OfferId, out var owner)
                        && owner.Offer.VariantId == component.VariantId && owner.Offer.SellerId == component.SupplierPartyId
                        && owner.Quantity == component.QuantityPolicy && owner.UnitsPerGift == component.UnitsPerGift);
                    if (!seen.Add((row.EffectiveCommitmentId, component.OfferId))) continue;
                    owners.Add(new(row.EffectiveCommitmentId, component.OfferId, component.VariantId,
                        component.SupplierPartyId, owner.FulfillmentResponsibility, owner.FulfillmentShippingTypeId,
                        owner.PhysicalWeightGrams));
                }
            }
        }
        var selectedRoutes = new List<CampaignAcceptedReversal>();
        foreach (var route in reversals)
        {
            token.ThrowIfCancellationRequested(); budget.ChargeWork(1);
            if (route.RevisionId == selected.RevisionId) selectedRoutes.Add(route);
        }
        return new(Array.AsReadOnly(selectedRoutes.ToArray()), Array.AsReadOnly(resources.ToArray()),
            Array.AsReadOnly(owners.ToArray()));
    }
}
