using System.Collections.ObjectModel;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

// Only the final-fenced full batch uses this request-local sidecar. No owner I/O,
// inference from proposals, reuse across carts or fabricated CommercialRevision.
internal static class CampaignCompositionPriceProofProjection
{
    internal static CampaignCompositionBatchProjection? Attach(CampaignCompositionBatchProjection projection,
        IReadOnlyList<CampaignRewardCandidatePreparation> candidates, string market,
        IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof>> unit,
        IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof>> packs,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        budget.ChargeWork((long)candidates.Count + projection.Partitions.Count);
        var byRevision = new Dictionary<Guid, CampaignRewardCandidatePreparation>();
        foreach (var c in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (!byRevision.TryAdd(c.Eligibility.RevisionId, c)) return null;
        }
        var partitions = new List<CampaignCompositionPartitionInput>(projection.Partitions.Count);
        foreach (var partition in projection.Partitions)
        {
            token.ThrowIfCancellationRequested();
            var seeds = new List<CampaignCompositionCandidateSeed>(partition.Candidates.Count);
            foreach (var seed in partition.Candidates)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                if (seed.PriceProofs is not null || !byRevision.TryGetValue(seed.Id.RevisionId, out var c)
                    || c.Eligibility.Eligible != true || c.Eligibility.CampaignId != seed.Id.CampaignId
                    || c.Eligibility.Currency != partition.Currency
                    || c.Eligibility.TermsFingerprint != seed.Header.TermsFingerprint || c.Terms is not { } terms
                    || terms.RevisionId != seed.Id.RevisionId || terms.CampaignId != seed.Id.CampaignId
                    || seed.Header.RevisionId != seed.Id.RevisionId || seed.Header.CampaignId != seed.Id.CampaignId
                    || seed.Header.RevisionNumber <= 0 || terms.TermsFingerprint != seed.Header.TermsFingerprint
                    || terms.Document.Currency != partition.Currency || seed.Header.Currency != partition.Currency
                    || c.PayloadHash != seed.PayloadHash || !CampaignCompositionInputReader.Fingerprint(seed.PayloadHash)
                    || !CampaignCompositionInputReader.Fingerprint(seed.Header.TermsFingerprint)) return null;
                budget.ChargeWork((long)terms.Document.Benefits.Count + seed.BenefitIds.Count);
                if (terms.Document.Benefits.Count != seed.BenefitIds.Count
                    || !seed.BenefitIds.ToHashSet().SetEquals(terms.Document.Benefits.Select(b => b.BenefitId))) return null;
                var unitIds = terms.Document.Benefits.Where(CampaignRewardSetPriceScopedPolicy.Supports)
                    .Select(b => b.BenefitId).ToHashSet();
                var packIds = terms.Document.Benefits.Where(CampaignRewardEconomicBundlePolicy.Supports)
                    .Select(b => b.BenefitId).ToHashSet();
                var u = new Dictionary<Guid, CampaignRewardSetPriceMatrixProof>();
                foreach (var (id, proof) in unit.GetValueOrDefault(seed.Id.RevisionId)
                    ?? new Dictionary<Guid, CampaignRewardSetPriceMatrixProof>())
                {
                    token.ThrowIfCancellationRequested();
                    if (!unitIds.Contains(id) || proof is null || proof.Market != market || proof.Currency != partition.Currency
                        || proof.Offers is null || proof.Bundles is null) return null;
                    budget.ChargeWork(1L + proof.Offers.Count + proof.Bundles.Count);
                    budget.ChargePayload(96L + 64L * proof.Offers.Count + 128L * proof.Bundles.Count);
                    u.Add(id, proof with { Offers = Array.AsReadOnly(proof.Offers.ToArray()),
                        Bundles = Array.AsReadOnly(proof.Bundles.ToArray()) });
                }
                var p = new Dictionary<Guid, CampaignRewardEconomicBundleProof>();
                foreach (var (id, proof) in packs.GetValueOrDefault(seed.Id.RevisionId)
                    ?? new Dictionary<Guid, CampaignRewardEconomicBundleProof>())
                {
                    token.ThrowIfCancellationRequested();
                    if (!packIds.Contains(id) || proof is null || proof.Market != market || proof.Currency != partition.Currency
                        || proof.Components is null) return null;
                    budget.ChargeWork(1L + proof.Components.Count + (proof.FullPaidOfferDemand?.Count ?? 0));
                    budget.ChargePayload(192L + 128L * proof.Components.Count + 48L * (proof.FullPaidOfferDemand?.Count ?? 0));
                    p.Add(id, proof with { Components = Array.AsReadOnly(proof.Components.ToArray()),
                        FullPaidOfferDemand = proof.FullPaidOfferDemand is null ? null :
                            new ReadOnlyDictionary<Guid, decimal>(new Dictionary<Guid, decimal>(proof.FullPaidOfferDemand)) });
                }
                budget.ChargePayload(256);
                seeds.Add(seed with { PriceProofs = new(seed.Id, seed.Header.RevisionNumber, seed.Header.TermsFingerprint,
                    seed.PayloadHash, new ReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof>(u),
                    new ReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof>(p)) });
            }
            partitions.Add(partition with { Candidates = seeds.AsReadOnly() });
        }
        return projection with { Partitions = partitions.AsReadOnly() };
    }
}
