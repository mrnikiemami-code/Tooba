using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Final verified S12 binding of the S13 deferred diagnostics. No accepted
/// selected plan or attributed shipping charge exists in this preview path.</summary>
internal static class CampaignRewardDeferredPreviewFence
{
    internal static bool Matches(Guid cartId, int cartVersion, CampaignCartEligibilityDecision final,
        CampaignRewardSnapshotTerms terms, IReadOnlyList<CampaignRewardShippingProposal> shipping,
        IReadOnlyList<CampaignRewardCreditProposal> credits, IReadOnlyList<CampaignRewardLoyaltyProposal>? loyalty = null)
    {
        if (final.Eligible != true || final.CampaignId != terms.CampaignId || final.RevisionId != terms.RevisionId
            || final.TermsFingerprint != terms.TermsFingerprint || final.Currency != terms.Document.Currency)
            return false;
        var expected = new CampaignRewardScopeStamp(cartId, cartVersion, final.CampaignId, final.RevisionId,
            final.TermsFingerprint, final.Currency, terms.CurrencyScale, final.LineIds);
        var shipIds = terms.Document.Benefits.Where(CampaignRewardShippingPolicy.Supports).Select(b => b.BenefitId).ToArray();
        var creditIds = terms.Document.Benefits.Where(CampaignRewardCreditPolicy.Supports).Select(b => b.BenefitId).ToArray();
        var loyaltyIds = terms.Document.Benefits.Where(CampaignRewardLoyaltyPolicy.Supports).Select(b => b.BenefitId).ToArray();
        var pointProposals = loyalty ?? [];
        bool Exact(IReadOnlyList<Guid> ids, IEnumerable<Guid> proposed)
        {
            var actual = proposed.ToArray();
            return ids.Count == actual.Length && ids.Distinct().Count() == ids.Count
                && actual.Distinct().Count() == actual.Length && actual.ToHashSet().SetEquals(ids);
        }

        return Exact(shipIds, shipping.Select(p => p.BenefitId)) && Exact(creditIds, credits.Select(p => p.BenefitId))
            && Exact(loyaltyIds, pointProposals.Select(p => p.BenefitId))
            && shipping.All(p => CampaignRewardDeferredBasisPolicy.MatchesScope(p.Scope, expected)
                && (p.Status is CampaignRewardDeferredStatus.Blocked or CampaignRewardDeferredStatus.Invalid)
                && p.Calculation is null && p.ExecutionGates.Contains("GATE-SHIPPING-QUOTE-SCOPE"))
            && credits.All(p => CampaignRewardDeferredBasisPolicy.MatchesScope(p.Scope, expected)
                && (p.Status is CampaignRewardDeferredStatus.PendingNetBasis or CampaignRewardDeferredStatus.Blocked
                    or CampaignRewardDeferredStatus.Invalid)
                && p.Calculation is null && p.ExecutionGates.Contains("GATE-CREDIT-REDEMPTION-RELEASE"))
            && pointProposals.All(p => CampaignRewardDeferredBasisPolicy.MatchesScope(p.Scope, expected)
                && (p.Status is CampaignRewardDeferredStatus.PendingNetBasis or CampaignRewardDeferredStatus.Blocked
                    or CampaignRewardDeferredStatus.Invalid)
                && p.Calculation is null && p.ExecutionGates.Contains("GATE-LOYALTY-PROGRAM-FUNDING"));
    }
}
