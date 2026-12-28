using System.Collections.ObjectModel;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

// Retain only actual same-read owner facts and exact customer selection input, after the final
// scope/revision/payload fence. No S13 proposal is converted into a proof.
internal static class CampaignCompositionGiftProofProjection
{
    internal static CampaignCompositionBatchProjection? Attach(CampaignCompositionBatchProjection projection,
        IReadOnlyList<CampaignRewardCandidatePreparation> candidates, CampaignFullGiftChoices choices,
        int channel, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        budget.ChargeWork((long)candidates.Count + projection.Partitions.Count);
        var byRevision = new Dictionary<Guid, CampaignRewardCandidatePreparation>();
        foreach (var c in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (!byRevision.TryAdd(c.Eligibility.RevisionId, c)) return null;
        }
        var partitions = new List<CampaignCompositionPartitionInput>();
        foreach (var partition in projection.Partitions)
        {
            var seeds = new List<CampaignCompositionCandidateSeed>();
            foreach (var seed in partition.Candidates)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                if (seed.GiftProofs is not null || !byRevision.TryGetValue(seed.Id.RevisionId, out var c)
                    || c.Eligibility.Eligible != true || c.Terms is not { } terms || c.Facts is not { } facts
                    || terms.RevisionId != seed.Id.RevisionId || terms.CampaignId != seed.Id.CampaignId
                    || terms.TermsFingerprint != seed.Header.TermsFingerprint || c.PayloadHash != seed.PayloadHash
                    || seed.Header.RevisionId != seed.Id.RevisionId || seed.Header.CampaignId != seed.Id.CampaignId
                    || seed.Header.RevisionNumber <= 0 || !CampaignCompositionInputReader.Fingerprint(seed.PayloadHash)
                    || c.Eligibility.CampaignId != seed.Id.CampaignId || c.Eligibility.TermsFingerprint != terms.TermsFingerprint
                    || terms.Document.Currency != partition.Currency || terms.CurrencyScale != partition.CurrencyScale
                    || facts.CurrencyScale != terms.CurrencyScale)
                    return null;
                budget.ChargeWork(terms.Document.Benefits.Count);
                var requests = choices.ForRevision(seed.Id.RevisionId);
                var ids = terms.Document.Benefits.Where(b => CampaignRewardGiftPolicy.Supports(b)
                    || CampaignRewardGiftPolicy.SupportsChoice(b)).Select(b => b.BenefitId).ToHashSet();
                if (ids.Count == 0)
                {
                    if (requests.Count != 0) return null;
                    seeds.Add(seed);
                    continue;
                }
                var selections = new Dictionary<Guid, CampaignRewardGiftChoiceRequest>();
                foreach (var (id, request) in requests)
                {
                    token.ThrowIfCancellationRequested();
                    budget.ChargeWork(1);
                    budget.ChargePayload(256);
                    if (id != request.BenefitId || !CampaignRewardGiftPolicy.MatchesChoiceTarget(terms, request)
                        || request.Selections is not { Count: 1 }) return null;
                    selections.Add(id, request with { Selections = Array.AsReadOnly(request.Selections.ToArray()) });
                }
                var gifts = new List<CampaignRewardEffectiveGift>();
                foreach (var g in facts.Gifts ?? [])
                {
                    token.ThrowIfCancellationRequested();
                    if (g is null || g.Original is null || g.Effective is null || !ids.Contains(g.Original.BenefitId)
                        || g.Original.Shares is null || g.Effective.Shares is null) return null;
                    budget.ChargeWork(1L + g.Original.Shares.Count + g.Effective.Shares.Count);
                    budget.ChargePayload(384L + 96L * ((long)g.Original.Shares.Count + g.Effective.Shares.Count));
                    gifts.Add(g with { Original = g.Original with { Shares = Array.AsReadOnly(g.Original.Shares.ToArray()) },
                        Effective = g.Effective with { Shares = Array.AsReadOnly(g.Effective.Shares.ToArray()) } });
                }
                var supply = new List<CampaignRewardGiftSupply>();
                foreach (var row in facts.GiftSupply ?? [])
                {
                    token.ThrowIfCancellationRequested();
                    if (row is null || row.Components is null) return null;
                    budget.ChargeWork(1L + row.Components.Count);
                    budget.ChargePayload(128L + 192L * row.Components.Count);
                    supply.Add(row with { Components = Array.AsReadOnly(row.Components.ToArray()) });
                }
                budget.ChargeWork((long)(facts.PaidOfferDemand?.Count ?? 0) + (facts.EligiblePartnerIds?.Count ?? 0));
                budget.ChargePayload(48L * (facts.PaidOfferDemand?.Count ?? 0) + 16L * (facts.EligiblePartnerIds?.Count ?? 0));
                // The independent paid-money basis is deliberately NOT retained in this gift sidecar.
                var frozen = new CampaignRewardCandidateFacts(facts.CurrencyScale, facts.RoundingMode, [], [],
                    facts.Gifts is null ? null : gifts.AsReadOnly(), facts.GiftSupply is null ? null : supply.AsReadOnly(),
                    facts.PaidOfferDemand is null ? null : new ReadOnlyDictionary<Guid, decimal>(
                        new Dictionary<Guid, decimal>(facts.PaidOfferDemand)),
                    EligiblePartnerIds: facts.EligiblePartnerIds is null ? null : Array.AsReadOnly(facts.EligiblePartnerIds.ToArray()));
                seeds.Add(seed with { GiftProofs = new(seed.Id, seed.Header.RevisionNumber,
                    terms.TermsFingerprint, seed.PayloadHash, channel, frozen,
                    new ReadOnlyDictionary<Guid, CampaignRewardGiftChoiceRequest>(selections)) });
            }
            partitions.Add(partition with { Candidates = seeds.AsReadOnly() });
        }
        return projection with { Partitions = partitions.AsReadOnly() };
    }
}
