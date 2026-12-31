using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

// Exact singleton code lane. Both coupon gates must authorize this exclusive
// selection policy; no code proof is inferred from terms, and an explicit code
// is never silently replaced by a different campaign. Auto lane is unchanged.
internal static class CampaignCouponPlanFence
{
    internal static bool Matches(CampaignSelectedMerchandiseCampaign source,
        CampaignCompositionAuthorityFacts authority, CampaignCompositionPolicySnapshot policy)
    {
        if (source is null || source.Terms?.Document is null || source.Candidate is null) return false;
        var terms = source.Terms;
        var code = terms.HasCoupon || terms.Document.Limits?.ClaimPolicy == "code";
        if (!code) return source.Coupon is null;
        var c = source.Candidate; var b = source.Coupon;
        if (!terms.HasCoupon || terms.Document.Limits?.ClaimPolicy != "code" || b is null
            || b.Reference == Guid.Empty || b.TokenId == Guid.Empty || b.Scope != authority.Scope
            || b.CartId != authority.CartId || b.CartVersion != authority.CartVersion
            || b.CampaignId != c.Id.CampaignId || b.RevisionId != c.Id.RevisionId
            || b.CommercialRevision != c.CommercialRevision || b.Policy != policy.Identity
            || b.ValidFrom > authority.EvaluatedAt || b.ValidUntil <= authority.EvaluatedAt
            || b.ValidFrom.UtcTicks % 10 != 0 || b.ValidUntil.UtcTicks % 10 != 0 || c.Gates is null)
            return false;
        foreach (var id in new[] { "GATE-COUPON-CODE-POLICY", "GATE-COUPON-ORDERING-EXCLUSIVITY" })
        {
            var decisions = c.Gates.Decisions.Where(x => x.GateId == id).Take(2).ToArray();
            if (decisions.Length != 1 || decisions[0].Status != CampaignGateStatus.SatisfiedByApprovedEvidence
                || decisions[0].Reason != CampaignGateReason.Verified || decisions[0].CampaignId != b.CampaignId
                || decisions[0].RevisionId != b.RevisionId || decisions[0].CommercialRevision != b.CommercialRevision
                || decisions[0].Scope != b.Scope || decisions[0].Policy != b.Policy
                || decisions[0].EffectiveFrom is not DateTimeOffset from || from > authority.EvaluatedAt
                || decisions[0].EffectiveTo is not DateTimeOffset until || until <= authority.EvaluatedAt
                || string.IsNullOrWhiteSpace(decisions[0].ProofReference)) return false;
        }
        return true;
    }

    internal static bool MatchesAcceptance(CampaignAcceptedOwnerEvidence owner, CampaignSelectedCompositionEvidence evidence,
        CampaignCompositionAuthorityFacts authority, CampaignCompositionPolicySnapshot policy) =>
        MatchesProposal(owner.ProtectedCouponReference, owner.Header.Subject,
            CampaignEconomicReadWindow.FromAccepted(owner.Header), evidence, authority, policy);

    internal static bool MatchesProposal(Guid? protectedCouponReference, CampaignPlanSubject subject,
        CampaignEconomicReadWindow window, CampaignSelectedCompositionEvidence evidence,
        CampaignCompositionAuthorityFacts authority, CampaignCompositionPolicySnapshot policy)
    {
        if (evidence is null || evidence.Sources is null) return false;
        if (protectedCouponReference is null)
            return evidence.Sources.All(s => s is not null && s.Coupon is null && s.Terms?.Document is not null
                && !s.Terms.HasCoupon && s.Terms.Document.Limits?.ClaimPolicy != "code");
        // Exclusive coupon lane, approved only by both gates. Best/First in the
        // normal lane is unaffected. Do not compare/fall back to unrelated auto campaigns.
        if (evidence.Sources.Count != 1 || evidence.Sources[0] is not { Coupon: { } binding } source
            || binding.Reference != protectedCouponReference || binding.Subject != subject
            || binding.ValidFrom > window.ValidFrom || binding.ValidUntil < window.ValidUntil)
            return false;
        return Matches(source, authority, policy);
    }
}
