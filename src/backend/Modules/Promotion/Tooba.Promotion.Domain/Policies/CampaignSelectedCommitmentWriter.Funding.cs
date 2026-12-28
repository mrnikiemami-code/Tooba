using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

internal static partial class CampaignSelectedCommitmentWriter
{
    private static void WriteFunding(CampaignCanonicalWriter w, CampaignSelectedCostPhasePreview preview,
        IReadOnlySet<CampaignSelectedBenefitId> awardedGifts, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        budget.ChargeWork(preview.Campaigns.Count);
        var granted = new List<CampaignSelectedBenefitFunding>();
        foreach (var campaign in preview.Campaigns)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(campaign.Benefits.Count);
            foreach (var b in campaign.Benefits)
                if (b.Cost.Portions.Count > 0 || awardedGifts.Contains(b.Cost.Id)) granted.Add(b);
        }
        // Cost phase orders candidate then benefit; this is proven canonical economic material.
        w.OrderedCount(granted.Count);
        foreach (var b in granted)
        {
            token.ThrowIfCancellationRequested();
            WriteId(w, b.Cost.Id);
            var v = b.Cost.Vector;
            w.Number(v.MerchandiseMinor); w.Number(v.ShippingMinor); w.Number(v.GiftCostMinor);
            w.Number(v.DeferredCreditMinor); w.Number(v.LoyaltyPoints);
            foreach (var p in w.SortedUnique(b.Cost.Portions, x => ((int)x.Dimension, x.SellerPartyId, x.LineId,
                x.PriceId, x.TierId, x.ComponentId, x.Shipping?.GroupId, x.Gift?.RowId),
                Comparer<(int, Guid, Guid?, Guid?, Guid?, Guid?, Guid?, Guid?)>.Default))
            {
                w.Number((int)p.Dimension); w.Number(p.Minor); w.Id(p.SellerPartyId); w.Id(p.LineId); w.Id(p.PriceId);
                w.Id(p.TierId); w.Id(p.ComponentId); w.Id(p.Shipping?.GroupId); w.Id(p.Gift?.RowId);
            }
            var plan = b.AuthoredPlan;
            var funding = b.Funding;
            w.Id(plan.PlanId); w.Text(plan.Mode);
            w.OrderedCount(plan.Allocations.Count);
            foreach (var allocation in plan.Allocations)
            {
                w.Id(allocation.AllocationId); w.Text(allocation.PartyType); w.Id(allocation.PartyId);
                w.Number(allocation.ShareBps ?? 10000);
            }
            w.OrderedCount(funding.Shares.Count);
            foreach (var s in funding.Shares)
            {
                w.Number((int)s.Dimension); w.Id(s.PlanId); w.Id(s.AllocationId); w.Number(s.AllocationOrder);
                w.Text(s.PartyType); w.Id(s.ProviderPartyId); w.Id(s.AttributedSellerPartyId); w.Number(s.Minor);
                w.Id(s.Limit.LimitId); w.Number(s.Limit.CapMinor); w.Id(s.GiftRowId);
                w.Id(s.EffectiveCommitmentId); w.Id(s.FrozenShareId);
            }
            // The first rounding happens over the whole dimension (or each frozen gift row),
            // never once per seller. Residual belongs to that aggregate allocation.
            budget.ChargeWork(funding.Shares.Count);
            var groups = funding.Shares.GroupBy(s => (s.Dimension, s.GiftRowId)).ToArray();
            budget.ChargeProduct(groups.Length, plan.Allocations.Count);
            foreach (var group in w.SortedUnique(groups, g => ((int)g.Key.Dimension, g.Key.GiftRowId),
                Comparer<(int, Guid?)>.Default))
            {
                w.Number((int)group.Key.Dimension); w.Id(group.Key.GiftRowId);
                long total = 0;
                var amounts = new Dictionary<Guid, long>();
                foreach (var s in group)
                {
                    token.ThrowIfCancellationRequested();
                    budget.ChargeWork(1);
                    if (!CampaignRewardMath.TryAddMinor(total, s.Minor, out total)) CampaignCanonicalWriter.Invalid();
                    if (!CampaignRewardMath.TryAddMinor(amounts.GetValueOrDefault(s.AllocationId), s.Minor, out var amount))
                        CampaignCanonicalWriter.Invalid();
                    amounts[s.AllocationId] = amount;
                }
                w.Number(total); w.OrderedCount(plan.Allocations.Count);
                foreach (var a in plan.Allocations)
                {
                    long amount = amounts.GetValueOrDefault(a.AllocationId);
                    long floor = (long)((Int128)total * (a.ShareBps ?? 10000) / 10000);
                    long residual = amount - floor;
                    if (residual is < 0 or > 1) CampaignCanonicalWriter.Invalid();
                    w.Id(a.AllocationId); w.Number(amount); w.Number(residual);
                }
            }
        }
    }

    private static void WriteCapacity(CampaignCanonicalWriter w, CampaignSelectedCapacityPhasePreview preview,
        CancellationToken token)
    {
        w.OrderedCount(preview.Movements.Count);
        foreach (var m in preview.Movements)
        {
            token.ThrowIfCancellationRequested();
            var b = m.Binding; var k = b.Identity;
            w.Number((int)k.Kind); w.Id(k.CampaignId); w.Text(k.Currency); w.Text(k.PartyType);
            w.Id(k.ProviderId); w.Id(k.CustomerId); w.Text(k.Period); w.Time(k.WindowStart); w.Time(b.WindowEnd);
            w.Id(b.CandidateId.RevisionId); w.Number(b.CommercialRevision); w.Text(b.TermsFingerprint); w.Text(b.PayloadHash);
            w.Text(b.GateProofReference); w.Text(b.BucketKey); w.Number(b.Scale); w.Text(b.LimitMode);
            w.Number(b.EffectiveLimitUnits); w.Number(b.OwnerVersion); w.Text(b.ProofReference);
            w.Number(m.Units); w.Number(m.AuthoredLimitUnits); w.Number(m.AvailableUnits);
        }
        // Both collections have the same normalized order, projected from the very same frozen
        // capacity index. Nonselected stock/budget rows are not copied or hashed per alternative.
        if (preview.UsedEntries.Count != preview.AdditionalDemands.Count) CampaignCanonicalWriter.Invalid();
        w.OrderedCount(preview.AdditionalDemands.Count);
        for (int i = 0; i < preview.AdditionalDemands.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var d = preview.AdditionalDemands[i]; var e = preview.UsedEntries[i]; var k = d.Key;
            if (e.Key != k || e.Scale != d.Scale) CampaignCanonicalWriter.Invalid();
            w.Number((int)k.Kind); w.Id(k.SupplierId); w.Id(k.OfferId); w.Text(k.BucketKey);
            w.Number(d.Scale); w.Number(d.Units); w.Number(e.AvailableUnits); w.Number(e.BaselineDemand);
            w.Number(e.OwnerVersion); w.Text(e.ProofReference);
        }
    }
}
