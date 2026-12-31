using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Reconcile selected gift intent and aggregate physical Offer demand across benefits.
/// Same-cart paid demand is counted once, never consumed again as an extra gift or package.
/// The result remains advisory until owner-versioned capacity is established by S14-07/08.</summary>
internal static class CampaignSelectedGiftDemandPolicy
{
    private sealed record Component(Guid OfferId, Guid VariantId, Guid SupplierId,
        CampaignRewardQuantityFact Policy, decimal Quantity);

    internal static bool TryAggregate(CampaignSelectedMerchandiseBasis basis,
        IReadOnlyList<CampaignSelectedGiftRecalculation> selected,
        ICampaignCompositionWorkBudget budget, CancellationToken token, out CampaignSelectedGiftAggregate? aggregate, CampaignSelectedMoneyIndex? paidIndex = null)
    {
        aggregate = null;
        token.ThrowIfCancellationRequested();
        var ids = new HashSet<CampaignSelectedBenefitId>();
        var commitments = new HashSet<Guid>();
        var pools = new Dictionary<Guid, CampaignSelectedGiftDemand>();
        long cost = 0;
        foreach (var item in selected)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            var award = item.Calculation;
            if (!ids.Add(item.Id) || item.ArithmeticScope.CandidateId != item.Id.CandidateId
                || item.ArithmeticScope.MerchandiseFingerprint != basis.MerchandiseFingerprint
                || award.RevisionId != item.Id.CandidateId.RevisionId || award.Currency != basis.Money.Currency.Code
                || award.CurrencyScale != basis.Money.Currency.Scale || award.CustomerChargeMinor != 0) return false;
            var components = new Dictionary<Guid, Component>();
            long awardCost = 0;
            foreach (var row in award.Rows)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1L + row.Components.Count + row.Shares.Count);
                if (row.EffectiveCommitmentId == Guid.Empty || !commitments.Add(row.EffectiveCommitmentId)
                    || row.CustomerChargeMinor != 0 || row.ProposedQuantity <= 0 || row.Components.Count == 0
                    || !CampaignRewardMath.TryAddMinor(awardCost, row.ProposedCostMinor, out awardCost)
                    || !CampaignRewardMath.TrySumMinor(row.Shares.Select(s => s.ProposedMinor), out var shares)
                    || shares != row.ProposedCostMinor) return false;
                foreach (var c in row.Components)
                {
                    if (c.OfferId == Guid.Empty || c.VariantId == Guid.Empty || c.SupplierPartyId != row.SupplierPartyId
                        || c.QuantityPolicy is null || !CampaignRewardMath.TryQuantity(c.ProposedQuantity,
                            c.QuantityPolicy.DecimalPlaces, c.QuantityPolicy.Step, false, false, out _)) return false;
                    decimal quantity;
                    try
                    {
                        quantity = checked(row.ProposedQuantity * c.UnitsPerGift);
                        if (quantity != c.ProposedQuantity || c.UnitsPerGift <= 0) return false;
                        if (components.TryGetValue(c.OfferId, out var prior))
                        {
                            if (prior.VariantId != c.VariantId || prior.SupplierId != c.SupplierPartyId
                                || prior.Policy != c.QuantityPolicy) return false;
                            quantity = checked(quantity + prior.Quantity);
                        }
                    }
                    catch (OverflowException) { return false; }
                    components[c.OfferId] = new(c.OfferId, c.VariantId, c.SupplierPartyId, c.QuantityPolicy, quantity);
                }
            }
            if (awardCost != award.ProposedCostMinor || !CampaignRewardMath.TryAddMinor(cost, awardCost, out cost)
                || components.Count != award.Demand.Count) return false;
            foreach (var demand in award.Demand)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                budget.ChargePayload(128);
                if (!components.Remove(demand.OfferId, out var component)
                    || demand.VariantId != component.VariantId || demand.SupplierPartyId != component.SupplierId
                    || demand.GiftQuantity != component.Quantity || demand.AvailableQuantity < 0
                    || !CampaignRewardMath.TryQuantity(demand.PaidQuantity, component.Policy.DecimalPlaces,
                        component.Policy.Step, false, true, out _)) return false;
                decimal gift = demand.GiftQuantity;
                try
                {
                    if (pools.TryGetValue(demand.OfferId, out var pool))
                    {
                        if (pool.VariantId != demand.VariantId || pool.SupplierPartyId != demand.SupplierPartyId
                            || pool.QuantityPolicy != component.Policy || pool.PaidQuantity != demand.PaidQuantity
                            || pool.AvailableQuantity != demand.AvailableQuantity) return false;
                        gift = checked(gift + pool.AdditionalGiftQuantity);
                    }
                    if (!CampaignRewardMath.TryQuantity(gift, component.Policy.DecimalPlaces,
                        component.Policy.Step, false, false, out _) || checked(demand.PaidQuantity + gift) > demand.AvailableQuantity)
                        return false;
                    pools[demand.OfferId] = new(demand.OfferId, demand.VariantId, demand.SupplierPartyId,
                        component.Policy, demand.PaidQuantity, gift, demand.AvailableQuantity);
                }
                catch (OverflowException) { return false; }
            }
        }
        // Full-cart paid demand comes from the owner reader, including other currency
        // partitions and paid bundle components. Reject even a lower-bound mismatch
        // with the directly purchased Offers visible in this partition.
        if (paidIndex is not null)
        {
            if (!ReferenceEquals(paidIndex.Basis, basis)) return false;
            foreach (var pool in pools.Values)
            {
                token.ThrowIfCancellationRequested(); budget.ChargeWork(1);
                if (!paidIndex.TryObserved(pool.OfferId, pool.SupplierPartyId, pool.VariantId, pool.QuantityPolicy,
                    budget, token, out var directlyPaid) || directlyPaid > pool.PaidQuantity) return false;
            }
        }
        else if (pools.Count > 0 && !CheckObservedPaid(basis, pools, budget, token)) return false;
        CampaignCompositionInputFreeze.ChargeSort(pools.Count, budget);
        aggregate = new(cost, Array.AsReadOnly(pools.Values.OrderBy(p => p.OfferId).ToArray()));
        return true;
    }

    private static bool CheckObservedPaid(CampaignSelectedMerchandiseBasis basis, Dictionary<Guid, CampaignSelectedGiftDemand> pools,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var observed = new Dictionary<Guid, decimal>();
        foreach (var group in basis.Money.Groups)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            if (group.Key.Bundle is not null || group.Key.OfferId is not Guid offer
                || !pools.TryGetValue(offer, out var pool)) continue;
            if (group.Key.SellerId != pool.SupplierPartyId || group.Key.VariantId != pool.VariantId
                || group.Key.QuantityPolicy != pool.QuantityPolicy
                || !CampaignRewardMath.TryQuantityFactor(group.Key.QuantityPrecision, out var factor)) return false;
            try { observed[offer] = checked(observed.GetValueOrDefault(offer) + (decimal)group.ScaledQuantity / factor); }
            catch (OverflowException) { return false; }
        }
        foreach (var (offer, paid) in observed)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            if (paid > pools[offer].PaidQuantity) return false;
        }
        return true;
    }
}
