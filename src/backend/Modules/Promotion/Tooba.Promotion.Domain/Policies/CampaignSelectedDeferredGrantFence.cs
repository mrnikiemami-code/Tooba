using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

internal static class CampaignSelectedDeferredGrantFence
{
    internal static bool TryPrepare(CampaignSelectedMerchandiseCampaign source, CampaignCompositionAuthorityFacts authority,
        CampaignCompositionPolicySnapshot policy, CampaignSelectedDeferredOwnerEvidence proof,
        IReadOnlyDictionary<Guid, CampaignPlanDimension> dimensions,
        IReadOnlyDictionary<CampaignCompositionResourceKey, CampaignCompositionResourceAuthority> resources,
        ICampaignCompositionWorkBudget budget, CancellationToken token,
        out ILookup<Guid, CampaignSelectedDeferredGrantBinding> byBenefit)
    {
        byBenefit = Array.Empty<CampaignSelectedDeferredGrantBinding>().ToLookup(b => b.BenefitId);
        var candidate = source.Candidate;
        if (proof.Id != candidate.Id || proof.CommercialRevision != candidate.CommercialRevision
            || proof.TermsFingerprint != candidate.TermsFingerprint || !CampaignCanonicalWriter.IsFingerprint(source.PayloadHash)
            || proof.PayloadHash != source.PayloadHash || proof.Scope != authority.Scope || proof.CartId != authority.CartId
            || proof.CartVersion != authority.CartVersion || proof.EvaluatedAt != authority.EvaluatedAt
            || proof.Currency != authority.Currency || proof.BaselineFingerprint != authority.BaselineFingerprint
            || proof.Policy != policy.Identity || !CampaignEconomicSalesChannel.IsKnown(authority.SalesChannel) || proof.SalesChannel != authority.SalesChannel
            || !proof.GrantBindingsComplete || proof.GrantBindings is null) return false;
        budget.ChargeWork((long)candidate.AuthorizedPaidSellers.Count + proof.GrantBindings.Count);
        budget.ChargePayload(64L * proof.GrantBindings.Count);
        var sellers = candidate.AuthorizedPaidSellers.ToHashSet();
        var seen = new HashSet<(Guid, CampaignCompositionResourceKey)>();
        foreach (var b in proof.GrantBindings)
        {
            token.ThrowIfCancellationRequested();
            if (b is null || b.Key is not { Kind: CampaignCompositionResourceKind.GrantDimension }
                || !dimensions.TryGetValue(b.BenefitId, out var dimension) || b.Key.Dimension != dimension
                || !sellers.Contains(b.Key.SellerId) || !resources.TryGetValue(b.Key, out var resource)
                || resource.Scale != 0 || resource.QuantityScaled != 1 || resource.ProofReference != b.ProofReference
                || !seen.Add((b.BenefitId, b.Key))) return false;
            budget.ChargePayload(4L * resource.ProofReference.Length);
        }
        byBenefit = proof.GrantBindings.ToLookup(b => b.BenefitId);
        return true;
    }

    internal static bool TryAllocate(bool positive, IEnumerable<CampaignSelectedDeferredGrantBinding> bindings,
        HashSet<CampaignCompositionResourceKey> spent, ICampaignCompositionWorkBudget budget, CancellationToken token,
        out IReadOnlyList<CampaignSelectedQuantitySlice> slices)
    {
        slices = [];
        if (!positive) return true;
        var result = new List<CampaignSelectedQuantitySlice>();
        foreach (var b in bindings)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1); budget.ChargePayload(96);
            if (!spent.Add(b.Key)) return false;
            result.Add(new(b.Key, 0, 0, 1));
        }
        if (result.Count == 0) return false;
        slices = result.AsReadOnly();
        return true;
    }
}
