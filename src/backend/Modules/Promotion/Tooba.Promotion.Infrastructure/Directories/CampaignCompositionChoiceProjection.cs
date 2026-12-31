using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

// A safe diagnostic projection only. All owner, revision, price and proposal fences
// have already run. No option is a reservation or a selected campaign.
internal static class CampaignCompositionChoiceProjection
{
    internal static IReadOnlyList<CheckoutGiftChoiceRequirement>? Project(CampaignCartEligibilityPreview preview,
        IReadOnlyList<CampaignRewardCandidatePreparation> candidates, CampaignRewardWorkBudget budget, CancellationToken token,
        CampaignCouponBinding? coupon = null)
    {
        var requirements = new List<CheckoutGiftChoiceRequirement>();
        foreach (var c in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (c.Eligibility.Eligible == false) continue;
            if (c.Eligibility.Eligible != true || c.Terms is not { } terms || c.Facts is not { } facts
                || facts.UnresolvedGates.Count != 0 || !CouponMatches(preview, c, terms, facts, coupon)
                || !Usable(c.GoodsProposals, p => p.Status) || !Usable(c.TierProposals, p => p.Status)
                || !Usable(c.SetPriceProposals, p => p.Status) || !Usable(c.EconomicBundleProposals, p => p.Status)
                || !Usable(c.GiftProposals, p => p.Status)
                || !Deferred(c.ShippingProposals, p => p.Status) || !Deferred(c.CreditProposals, p => p.Status)
                || !Deferred(c.LoyaltyProposals, p => p.Status) || c.GiftChoiceProposals is null)
                return null;
            foreach (var choice in c.GiftChoiceProposals)
            {
                if (choice.Status == CampaignRewardGiftChoiceStatus.Selected) continue;
                // GiftUnavailable can mean missing proof, not a proved zero/no-award.
                if (choice.Status != CampaignRewardGiftChoiceStatus.ChoiceRequired || choice.Calculation is not null
                    || choice.Options.Count is < 1 or > 20 || choice.CampaignId != terms.CampaignId
                    || choice.RevisionId != terms.RevisionId || choice.TermsFingerprint != terms.TermsFingerprint
                    || choice.Currency != c.Eligibility.Currency || choice.CurrencyScale != terms.CurrencyScale)
                    return null;
                budget.ChargeWork(2L * choice.Options.Count);
                var options = new List<CheckoutGiftChoiceOption>(choice.Options.Count);
                var rows = new HashSet<Guid>();
                foreach (var option in choice.Options)
                {
                    token.ThrowIfCancellationRequested();
                    if (option is null) return null;
                    var s = option.Selection;
                    if (s is null || s.RowId == Guid.Empty || s.EffectiveCommitmentId == Guid.Empty || !rows.Add(s.RowId)
                        || !(option.RowKind == "offer" && option.OfferId is Guid offer && offer != Guid.Empty
                            && option.BundleId is null && option.BundleRevision is null && s.CompositionFingerprint is null
                            || option.RowKind == "bundle" && option.OfferId is null && option.BundleId is Guid bundle
                            && bundle != Guid.Empty && option.BundleRevision is > 0 && Fingerprint(s.CompositionFingerprint)))
                        return null;
                    budget.ChargePayload(200L + (s.CompositionFingerprint?.Length ?? 0));
                    options.Add(new(new(choice.CampaignId, choice.RevisionId, choice.TermsFingerprint,
                        choice.BenefitId, s.RowId, s.EffectiveCommitmentId, s.CompositionFingerprint),
                        option.RowKind, option.OfferId, option.BundleId, option.BundleRevision));
                }
                requirements.Add(new(preview.CartId, preview.CartVersion, choice.Currency,
                    Array.AsReadOnly(options.OrderBy(o => o.Selection.RowId).ToArray())));
            }
        }
        return Array.AsReadOnly(requirements.ToArray());
    }

    private static bool CouponMatches(CampaignCartEligibilityPreview preview, CampaignRewardCandidatePreparation candidate,
        CampaignRewardSnapshotTerms terms, CampaignRewardCandidateFacts facts, CampaignCouponBinding? binding)
    {
        bool code = terms.HasCoupon || terms.Document.Limits?.ClaimPolicy == "code"
            || (facts.ExecutionGates ?? []).Contains("GATE-COUPON-CODE-POLICY");
        if (!code) return binding is null;
        return binding is not null && terms.HasCoupon && terms.Document.Limits?.ClaimPolicy == "code"
            && binding.CartId == preview.CartId && binding.CartVersion == preview.CartVersion
            && binding.Scope.Market == preview.Market && binding.CampaignId == candidate.Eligibility.CampaignId
            && binding.RevisionId == candidate.Eligibility.RevisionId
            && binding.ValidFrom <= preview.EvaluatedAt && preview.EvaluatedAt < binding.ValidUntil;
    }

    private static bool Usable<T>(IReadOnlyList<T>? proposals, Func<T, CampaignRewardGoodsStatus> status) =>
        proposals is not null && proposals.All(p => status(p) is CampaignRewardGoodsStatus.Calculated or CampaignRewardGoodsStatus.NoAward);

    // PendingNetBasis is intentional until an accepted direct merchandise plan exists.
    private static bool Deferred<T>(IReadOnlyList<T>? proposals, Func<T, CampaignRewardDeferredStatus> status) =>
        proposals is not null && proposals.All(p => status(p) is CampaignRewardDeferredStatus.Calculated
            or CampaignRewardDeferredStatus.NoAward or CampaignRewardDeferredStatus.PendingNetBasis);

    private static bool Fingerprint(string? value) => value is { Length: 64 }
        && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
