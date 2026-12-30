using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

// Final-fenced structural projection and the one Pricing/Catalog read from S13.
// No new I/O, no fallback rounding, no independent proposal summation.
internal static class CampaignSelectedMerchandiseProjection
{
    internal static CampaignCompositionBatchProjection Prepare(CampaignCompositionBatchProjection projection,
        IReadOnlyDictionary<string, IReadOnlyList<EligibilityPurchase>> paid,
        IReadOnlyList<CampaignRewardCandidatePreparation> candidates, QuantityRoundingMode? ownerRounding,
        CampaignRewardWorkBudget budget, CancellationToken token, bool prepareEmptyQuoteBasis = false)
    {
        token.ThrowIfCancellationRequested();
        budget.ChargeWork((long)projection.Partitions.Count + candidates.Count);
        var byRevision = candidates.ToDictionary(c => c.Eligibility.RevisionId);
        var partitions = new List<CampaignCompositionPartitionInput>(projection.Partitions.Count);
        foreach (var partition in projection.Partitions)
        {
            token.ThrowIfCancellationRequested();
            CampaignSelectedMerchandisePreparation preparation;
            if (partition.Candidates.Count == 0 && !prepareEmptyQuoteBasis)
                preparation = new(CampaignSelectedMerchandiseStatus.NotRequired);
            else if (!paid.TryGetValue(partition.Currency, out var purchases) || !MatchesPaid(partition, purchases, budget, token))
                preparation = new(CampaignSelectedMerchandiseStatus.UnprovedPaidBasis);
            else
            {
                budget.ChargeWork(partition.Candidates.Count);
                // The global setting is read once by S13; candidate facts must not
                // disagree. No owner rounding mode can be inferred from a quote.
                var consistent = partition.Candidates.All(c => byRevision.TryGetValue(c.Id.RevisionId, out var source)
                    && source.Facts is { } facts && facts.RoundingMode == ownerRounding
                    && facts.CurrencyScale == partition.CurrencyScale);
                preparation = CampaignSelectedMerchandiseBasisCompiler.Prepare(projection.Scope,
                    projection.CartId, projection.CartVersion, projection.EvaluatedAt,
                    partition.Currency, partition.CurrencyScale, consistent ? ownerRounding : null,
                    purchases, budget, token);
            }
            partitions.Add(partition with { MerchandisePreparation = preparation });
        }
        return projection with { Partitions = partitions.AsReadOnly() };
    }

    private static bool MatchesPaid(CampaignCompositionPartitionInput partition,
        IReadOnlyList<EligibilityPurchase> purchases, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        if (purchases.Count != partition.PaidLines.Count) return false;
        budget.ChargeWork(2L * purchases.Count);
        budget.ChargePayload(40L * purchases.Count);
        var expected = partition.PaidLines.ToDictionary(p => p.Purchase.LineId);
        foreach (var p in purchases)
        {
            token.ThrowIfCancellationRequested();
            if (!expected.Remove(p.LineId, out var row) || row.Purchase != CampaignCartEligibilityReader.MapPurchase(p)
                || !SameFacts(row.OwnerFacts, p.RewardFacts, budget)) return false;
        }
        return expected.Count == 0;
    }

    // Structural mapper freezes bundle component lists, so compare value identities
    // instead of record/list reference equality. No invented resource or supply proof.
    private static bool SameFacts(CampaignRewardPaidLineFacts? left, CampaignRewardPaidLineFacts? right,
        CampaignRewardWorkBudget budget)
    {
        if (left is null || right is null) return left is null && right is null;
        if (left.LineId != right.LineId || left.Quantity != right.Quantity || left.Offer != right.Offer || left.Price != right.Price)
            return false;
        if (left.Components is null || right.Components is null) return left.Components is null && right.Components is null;
        budget.ChargeWork((long)left.Components.Count + right.Components.Count);
        return left.Components.SequenceEqual(right.Components);
    }
}
