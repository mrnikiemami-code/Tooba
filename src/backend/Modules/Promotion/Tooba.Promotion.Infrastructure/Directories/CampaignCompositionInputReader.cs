using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

// Structural admission to S14, not economic admission. Consumes the single S12/S13
// read under its existing budget; no owner reads, second evaluation, or policy defaults.
internal static class CampaignCompositionInputReader
{
    internal static bool MatchesFence(CampaignCompositionEvidence before,
        IReadOnlyList<CampaignCompositionRevisionHeader> headers, IReadOnlyList<CampaignCompositionSellingConsent> consents) =>
        before.Complete && before.Revisions.SequenceEqual(headers) && before.SellingConsents.SequenceEqual(consents);

    internal static bool IsComplete(CampaignCartEligibilityPreview preview, IReadOnlyList<CampaignRewardCandidatePreparation> candidates,
        CampaignCompositionEvidence? evidence, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (evidence is not { Complete: true } || candidates.Count != preview.Decisions.Count) return false;
        budget.ChargeWork((long)evidence.Currencies.Count + evidence.Revisions.Count + evidence.SellingConsents.Count + candidates.Count);
        var currencies = evidence.Currencies.ToHashSet(StringComparer.Ordinal);
        if (currencies.Count != evidence.Currencies.Count || currencies.Any(c => !Currency(c))) return false;

        var headers = new Dictionary<Guid, CampaignCompositionRevisionHeader>();
        var campaigns = new HashSet<Guid>();
        foreach (var h in evidence.Revisions)
        {
            token.ThrowIfCancellationRequested();
            if (h.CampaignId == Guid.Empty || h.RevisionId == Guid.Empty || h.RevisionNumber <= 0
                || !Fingerprint(h.TermsFingerprint) || !currencies.Contains(h.Currency) || h.SellerPartyId == Guid.Empty
                || h.Market is not null && h.Market != preview.Market || h.EffectiveFrom > preview.EvaluatedAt
                || h.EffectiveTo is { } end && preview.EvaluatedAt >= end
                || h.ConfirmedAt is not { } confirmed || h.PublishedAt is not { } published || h.ActivatedAt is not { } activated
                || confirmed > published || published > activated || activated > preview.EvaluatedAt
                || !headers.TryAdd(h.RevisionId, h) || !campaigns.Add(h.CampaignId)) return false;
        }

        var consent = new Dictionary<(Guid Revision, Guid Seller), CampaignCompositionSellingConsent>();
        var requests = new HashSet<Guid>();
        foreach (var c in evidence.SellingConsents)
        {
            token.ThrowIfCancellationRequested();
            if (!evidence.Marketplace || !headers.TryGetValue(c.RevisionId, out var h) || h.SellerPartyId is not null
                || c.SellerPartyId == Guid.Empty || c.RequestId == Guid.Empty || c.RespondedAt > preview.EvaluatedAt
                || h.ParticipationDeadline != c.ResponseDeadline
                || !CampaignEligibilitySnapshotReader.IsTimelySellingConsent(c.Roles, c.RespondedAt, c.ResponseDeadline)
                || !requests.Add(c.RequestId) || !consent.TryAdd((c.RevisionId, c.SellerPartyId), c)) return false;
        }

        var seen = new HashSet<Guid>();
        var scales = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < candidates.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var candidate = candidates[i];
            var d = preview.Decisions[i];
            if (candidate.Eligibility != d || !headers.TryGetValue(d.RevisionId, out var h)
                || !seen.Add(d.RevisionId) || d.CampaignId != h.CampaignId || d.CampaignRevision != h.RevisionNumber
                || d.TermsFingerprint != h.TermsFingerprint || d.Currency != h.Currency || d.Eligible is null
                || d.PromotionId is not Guid promotion || promotion == Guid.Empty
                || d.VersionId is not Guid version || version == Guid.Empty || d.RuleVersion is null or <= 0)
                return false;
            if (d.Eligible == false)
            {
                if (candidate.Status != "NOT_ELIGIBLE" || candidate.Terms is not null
                    || candidate.PayloadHash is not null || candidate.Facts is not null) return false;
                continue;
            }

            if (candidate.Terms is not { } terms || candidate.Facts is not { } facts || !Fingerprint(candidate.PayloadHash)
                || terms.CampaignId != d.CampaignId || terms.RevisionId != d.RevisionId || terms.TermsFingerprint != d.TermsFingerprint
                || terms.PromotionId == Guid.Empty || terms.PromotionId != d.PromotionId || terms.PromotionVersionId == Guid.Empty
                || terms.PromotionVersionId != d.VersionId || terms.RuleVersion <= 0 || terms.RuleVersion != d.RuleVersion
                || terms.SellerPartyId != h.SellerPartyId || terms.Document.Currency != d.Currency
                || terms.Document.ParticipationDeadline != h.ParticipationDeadline
                || terms.CurrencyScale is < 0 or > 4 || facts.CurrencyScale != terms.CurrencyScale
                || (scales.TryGetValue(d.Currency, out var scale) && scale != terms.CurrencyScale))
                return false;
            scales[d.Currency] = terms.CurrencyScale;
            budget.ChargeWork((long)d.LineIds.Count + d.Purchases.Count + facts.PaidLines.Count
                + d.SourceVersions.Count + 12L * terms.Document.Benefits.Count);
            var lineIds = d.LineIds.ToHashSet();
            if (lineIds.Count == 0 || lineIds.Contains(Guid.Empty) || lineIds.Count != d.LineIds.Count
                || lineIds.Count != d.Purchases.Count || !lineIds.SetEquals(d.Purchases.Select(p => p.LineId))
                || lineIds.Count != facts.PaidLines.Count || !lineIds.SetEquals(facts.PaidLines.Select(p => p.LineId))
                || d.Purchases.Any(p => p.SellerId == Guid.Empty || (h.SellerPartyId is Guid seller
                    ? p.SellerId != seller : evidence.Marketplace && !consent.ContainsKey((h.RevisionId, p.SellerId))))
                || !PaidBasisMatches(d, facts, terms.CurrencyScale, preview.EvaluatedAt, budget)
                || !HasBenefitCoverage(candidate, terms.Document.Benefits))
                return false;
        }
        return seen.Count == headers.Count;
    }

    // Reconcile identities already compiled by S13; no new pricing/rounding algorithm.
    private static bool PaidBasisMatches(CampaignCartEligibilityDecision d, CampaignRewardCandidateFacts facts,
        int scale, DateTimeOffset evaluatedAt, CampaignRewardWorkBudget budget)
    {
        if (facts.PaidMoneyBasis is not { } basis || basis.Currency.Code != d.Currency || basis.Currency.Scale != scale
            || facts.RoundingMode is null || !Enum.IsDefined(facts.RoundingMode.Value)) return false;
        budget.ChargeWork(basis.Groups.Sum(g => 1L + g.Lines.Count));
        var purchases = d.Purchases.ToDictionary(p => p.LineId);
        var owners = facts.PaidLines.ToDictionary(p => p.LineId);
        var seen = new HashSet<Guid>();
        foreach (var group in basis.Groups)
        {
            foreach (var line in group.Lines)
            {
                if (!seen.Add(line.LineId) || !purchases.TryGetValue(line.LineId, out var p)
                    || !owners.TryGetValue(line.LineId, out var owner) || owner.Price is not { } price
                    || group.Key.SellerId != p.SellerId || group.Key.Price != price
                    || p.PriceId != price.PriceId || price.PriceId == Guid.Empty || price.Currency != d.Currency
                    || price.ValidFrom > evaluatedAt || price.ValidTo is { } end && evaluatedAt >= end)
                    return false;
            }
        }
        return seen.Count == purchases.Count;
    }

    // One proposal per supported family per benefit. Tier gifts require BOTH a tier
    // proposal and a gift proposal; one global distinct BenefitId check is incorrect.
    // Nonapplicable lists must be present and empty, not null or omitted.
    internal static bool HasBenefitCoverage(CampaignRewardCandidatePreparation candidate, IReadOnlyList<BenefitInput> benefits)
    {
        var ids = benefits.Select(b => b.BenefitId).ToHashSet();
        if (ids.Count == 0 || ids.Contains(Guid.Empty) || ids.Count != benefits.Count
            || candidate.LimitProposal is null) return false;
        var goods = Expected(CampaignRewardGoodsPolicy.Supports);
        var tiers = Expected(b => b.Form == CampaignContractRules.Tiered);
        var setPrice = Expected(CampaignRewardSetPriceScopedPolicy.Supports);
        var bundles = Expected(CampaignRewardEconomicBundlePolicy.Supports);
        var gifts = Expected(CampaignRewardGiftPolicy.Supports);
        var choices = Expected(CampaignRewardGiftPolicy.SupportsChoice);
        var shipping = Expected(CampaignRewardShippingPolicy.Supports);
        var credit = Expected(CampaignRewardCreditPolicy.Supports);
        var loyalty = Expected(CampaignRewardLoyaltyPolicy.Supports);
        var covered = goods.Concat(tiers).Concat(setPrice).Concat(bundles).Concat(gifts).Concat(choices)
            .Concat(shipping).Concat(credit).Concat(loyalty).ToHashSet();
        return ids.SetEquals(covered)
            && Exact(goods, candidate.GoodsProposals, p => p.BenefitId, p => Enum.IsDefined(p.Status))
            && Exact(tiers, candidate.TierProposals, p => p.BenefitId, p => Enum.IsDefined(p.Status))
            && Exact(setPrice, candidate.SetPriceProposals, p => p.BenefitId, p => Enum.IsDefined(p.Status))
            && Exact(bundles, candidate.EconomicBundleProposals, p => p.BenefitId, p => Enum.IsDefined(p.Status))
            && Exact(gifts, candidate.GiftProposals, p => p.BenefitId, p => Enum.IsDefined(p.Status))
            && Exact(choices, candidate.GiftChoiceProposals, p => p.BenefitId, p => Enum.IsDefined(p.Status))
            && Exact(shipping, candidate.ShippingProposals, p => p.BenefitId, p => Enum.IsDefined(p.Status))
            && Exact(credit, candidate.CreditProposals, p => p.BenefitId, p => Enum.IsDefined(p.Status))
            && Exact(loyalty, candidate.LoyaltyProposals, p => p.BenefitId, p => Enum.IsDefined(p.Status))
            && Exact(ids, candidate.CostProposals, p => p.BenefitId, p => Enum.IsDefined(p.Status));

        HashSet<Guid> Expected(Func<BenefitInput, bool> supports) => benefits.Where(supports).Select(b => b.BenefitId).ToHashSet();
    }

    private static bool Exact<T>(HashSet<Guid> expected, IReadOnlyList<T>? actual, Func<T, Guid> id, Func<T, bool> valid)
        where T : class
    {
        if (actual is null || actual.Count != expected.Count) return false;
        var seen = new HashSet<Guid>();
        return actual.All(p => p is not null && valid(p) && expected.Contains(id(p)) && seen.Add(id(p)));
    }

    private static bool Currency(string? value) => value is { Length: 3 } && value.All(c => c is >= 'A' and <= 'Z');
    internal static bool Fingerprint(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
