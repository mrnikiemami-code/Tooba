using System.Collections.ObjectModel;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

// Shared monetary attribution fence for canonical fresh merchandise calculations;
// quantity bounds are not an exclusivity proof.
internal static class CampaignSelectedMerchandiseMoneyFence
{
    internal static bool TryApply(CampaignSelectedMerchandiseScope scope,
        IReadOnlyDictionary<Guid, long> wholeRemaining, IReadOnlyList<CampaignRewardGoodsLine> lines,
        long discountMinor, long postMinor, ICampaignCompositionWorkBudget budget, CancellationToken token,
        out IReadOnlyDictionary<Guid, long>? remainingByLine, out long totalRemaining)
    {
        remainingByLine = null;
        totalRemaining = 0;
        token.ThrowIfCancellationRequested();
        if (lines is null || lines.Count != scope.RemainingByLine.Count
            || !CampaignRewardMath.TrySubtractMinor(scope.TotalRemainingMinor, discountMinor, out var expectedPost)
            || expectedPost != postMinor) return false;
        budget.ChargeWork((long)wholeRemaining.Count + lines.Count);
        budget.ChargePayload(40L * wholeRemaining.Count + 64L * lines.Count);
        var frozen = new Dictionary<Guid, long>(wholeRemaining);
        var expected = new Dictionary<Guid, (CampaignRewardPaidGroupKey Key, CampaignRewardPaidMoneyLine Line)>();
        foreach (var group in scope.Original.Groups)
            foreach (var line in group.Lines)
                expected.Add(line.LineId, (group.Key, line));
        if (!CampaignRewardMath.TrySumMinor(frozen.Values, out var priorTotal)) return false;
        long discount = 0, after = 0;
        foreach (var row in lines)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            if (!expected.Remove(row.LineId, out var match) || row.SellerId != match.Key.SellerId
                || row.PriceId != match.Key.Price.PriceId || row.OfferId != match.Key.OfferId
                || row.ProductId != match.Key.ProductId || row.Bundle != match.Key.Bundle
                || row.QuantityPrecision != match.Key.QuantityPrecision || row.MatchedQuantityScaled != match.Line.ScaledQuantity
                || row.ConsumedQuantityScaled < 0 || row.ConsumedQuantityScaled > match.Line.ScaledQuantity
                || (row.ConsumedQuantityScaled == 0 && row.DiscountMinor != 0)
                || row.OriginalBaseMinor != match.Line.BaseMinor || !frozen.TryGetValue(row.LineId, out var prior) || row.PreBenefitMinor != prior
                || !CampaignRewardMath.TrySubtractMinor(row.PreBenefitMinor, row.DiscountMinor, out var remaining)
                || remaining != row.RemainingMinor || !CampaignRewardMath.TryAddMinor(discount, row.DiscountMinor, out discount)
                || !CampaignRewardMath.TryAddMinor(after, remaining, out after)) return false;
            frozen[row.LineId] = remaining;
        }
        if (expected.Count != 0 || discount != discountMinor || after != postMinor
            || !CampaignRewardMath.TrySumMinor(frozen.Values, out var total)
            || !CampaignRewardMath.TrySubtractMinor(priorTotal, discount, out var conserved) || total != conserved)
            return false;

        remainingByLine = new ReadOnlyDictionary<Guid, long>(frozen);
        totalRemaining = total;
        return true;
    }
}
