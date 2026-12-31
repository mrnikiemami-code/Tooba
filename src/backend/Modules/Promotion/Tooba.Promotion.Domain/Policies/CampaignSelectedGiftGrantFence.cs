using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

// Owner resource identity is never inferred from gift Offer, benefit ID or commitment ID.
// Grant exclusivity is a separate dimension from physical stock and paid quantity.
internal static class CampaignSelectedGiftGrantFence
{
    internal static bool TryPrepare(CampaignSelectedMerchandiseCampaign source, CampaignSelectedGiftOwnerEvidence proof,
        IReadOnlyDictionary<CampaignCompositionResourceKey, CampaignCompositionResourceAuthority> resources,
        ICampaignCompositionWorkBudget budget, CancellationToken token,
        out ILookup<Guid, CampaignSelectedGiftGrantBinding> byBenefit)
    {
        byBenefit = Array.Empty<CampaignSelectedGiftGrantBinding>().ToLookup(b => b.BenefitId);
        var terms = source.Terms.Gifts;
        if (terms is null || proof.Facts.Gifts is not { } facts) return false;
        budget.ChargeWork((long)terms.Count + facts.Count + proof.GrantBindings.Count + source.Candidate.AuthorizedPaidSellers.Count);
        budget.ChargePayload(64L * (terms.Count + (long)facts.Count + proof.GrantBindings.Count));
        var originals = new Dictionary<Guid, CampaignRewardGiftCommitment>();
        foreach (var t in terms)
        {
            token.ThrowIfCancellationRequested();
            if (t is null || !originals.TryAdd(t.CommitmentId, t)) return false;
        }
        var effective = new Dictionary<Guid, CampaignRewardEffectiveGift>();
        foreach (var f in facts)
        {
            token.ThrowIfCancellationRequested();
            if (f?.Original is null || f.Effective is null || !effective.TryAdd(f.Original.CommitmentId, f)) return false;
        }
        var sellers = source.Candidate.AuthorizedPaidSellers.ToHashSet();
        var seen = new HashSet<(Guid, Guid, CampaignCompositionResourceKey)>();
        foreach (var binding in proof.GrantBindings)
        {
            token.ThrowIfCancellationRequested();
            if (binding is null || binding.Key is not { Kind: CampaignCompositionResourceKind.GrantDimension,
                    Dimension: CampaignPlanDimension.GiftCost } key
                || !sellers.Contains(key.SellerId) || !resources.TryGetValue(key, out var resource)
                || resource.Scale != 0 || resource.QuantityScaled != 1 || resource.ProofReference != binding.ProofReference
                || !originals.TryGetValue(binding.OriginalCommitmentId, out var t)
                || t.BenefitId != binding.BenefitId || (t.GiftItemId ?? t.TierGiftId) != binding.RowId
                || !effective.TryGetValue(binding.OriginalCommitmentId, out var f)
                || f.Effective.CommitmentId != binding.EffectiveCommitmentId || f.Effective.SupplierPartyId != binding.SupplierPartyId
                || !seen.Add((binding.BenefitId, binding.RowId, key))) return false;
            budget.ChargePayload(4L * resource.ProofReference.Length);
        }
        byBenefit = proof.GrantBindings.ToLookup(b => b.BenefitId);
        return true;
    }

    internal static bool TryAllocate(CampaignSelectedGiftRecalculation award, IEnumerable<CampaignSelectedGiftGrantBinding> bindings,
        HashSet<CampaignCompositionResourceKey> spent, ICampaignCompositionWorkBudget budget, CancellationToken token,
        out IReadOnlyList<CampaignSelectedQuantitySlice> slices)
    {
        slices = [];
        var byRow = bindings.ToLookup(b => { token.ThrowIfCancellationRequested(); budget.ChargeWork(1); return b.RowId; });
        var keys = new HashSet<CampaignCompositionResourceKey>();
        var result = new List<CampaignSelectedQuantitySlice>();
        foreach (var row in award.Calculation.Rows)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            var found = false;
            foreach (var binding in byRow[row.RowId])
            {
                budget.ChargeWork(1);
                token.ThrowIfCancellationRequested();
                if (binding.OriginalCommitmentId != row.OriginalCommitmentId || binding.EffectiveCommitmentId != row.EffectiveCommitmentId
                    || binding.SupplierPartyId != row.SupplierPartyId) return false;
                found = true;
                if (!keys.Add(binding.Key)) continue; // union within the same authored application
                if (spent.Contains(binding.Key)) return false;
                budget.ChargePayload(96);
                result.Add(new(binding.Key, 0, 0, 1));
            }
            if (!found) return false;
        }
        spent.UnionWith(keys);
        slices = result.AsReadOnly();
        return true;
    }
}
