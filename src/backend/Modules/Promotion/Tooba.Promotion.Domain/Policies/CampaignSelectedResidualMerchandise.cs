using System.Collections.ObjectModel;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

// Pure projection from the actual consumed ledger. Not a new cart, eligibility
// decision, independent quote or re-rounding of the remaining paid units.
internal static class CampaignSelectedResidualMerchandise
{
    internal static bool TryPrepare(CampaignSelectedMerchandiseScope full, CampaignSelectedQuantityFence quantities,
        ICampaignCompositionWorkBudget budget, CancellationToken token, out CampaignSelectedMerchandiseScope? residual)
    {
        residual = null;
        var groups = new List<CampaignRewardPaidMoneyGroup>();
        var available = new Dictionary<Guid, long>();
        long total = 0;
        foreach (var g in full.Original.Groups)
        {
            token.ThrowIfCancellationRequested();
            var lines = new List<CampaignRewardPaidMoneyLine>();
            long groupQty = 0, groupBase = 0;
            foreach (var l in g.Lines)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                var used = quantities.Consumed(l.LineId);
                if (used < 0 || used > l.ScaledQuantity
                    || !full.RemainingByLine.TryGetValue(l.LineId, out var payable)
                    || !CampaignRewardMath.IsMinor(payable) || payable > l.BaseMinor) return false;

                long free = l.ScaledQuantity - used;
                if (free == 0) continue; // no further application on fully consumed units
                var line = l;
                if (used == 0)
                {
                    if (payable != l.BaseMinor) return false;
                }
                else
                {
                    // Independently prove an exact partition of the *allocated* original amount.
                    // A fractional or residual-cent allocation is ambiguous and requires an
                    // owner-approved split proof. No arbitrary proportional rounding.
                    if (!TryExactInteger(l.ExactMinor, out var original) || original != l.BaseMinor
                        || !CampaignRewardMath.TryExtended(g.Key.UnitMinor, free, g.Key.QuantityPrecision, out var raw)
                        || !TryExactInteger(raw, out var freeBase) || freeBase > payable
                        || !CampaignRewardMath.TrySubtractMinor(l.BaseMinor, freeBase, out var consumedBase)
                        || !CampaignRewardMath.TrySubtractMinor(l.BaseMinor, payable, out var priorDiscount)
                        || priorDiscount > consumedBase) return false;
                    line = l with { ScaledQuantity = free, ExactMinor = raw, BaseMinor = freeBase };
                }
                if (!CampaignRewardMath.TryQuantityFactor(g.Key.QuantityPrecision, out var factor)
                    || !CampaignRewardMath.TryQuantity((decimal)free / factor, g.Key.QuantityPrecision,
                        g.Key.QuantityPolicy?.Step, g.Key.Bundle is not null, false, out var checkedQty)
                    || checkedQty != free || !available.TryAdd(l.LineId, line.BaseMinor)
                    || !CampaignRewardMath.TryAddMinor(groupQty, free, out groupQty)
                    || !CampaignRewardMath.TryAddMinor(groupBase, line.BaseMinor, out groupBase)) return false;
                budget.ChargePayload(96);
                lines.Add(line);
            }
            if (lines.Count == 0) continue;
            if (!CampaignRewardMath.TryExtended(g.Key.UnitMinor, groupQty, g.Key.QuantityPrecision, out var exact)
                || !CampaignRewardMath.TryAddMinor(total, groupBase, out total)) return false;
            groups.Add(new(g.Key, groupQty, exact, groupBase, lines.AsReadOnly(), g.OwnerBaseRounding));
        }
        // A wholly exhausted scope has no input to existing S13 policies. Keep Unknown
        // rather than synthesizing a zero award (eligibility and non-cash benefits may differ).
        if (available.Count == 0) return false;
        residual = new(full.CandidateId, full.MerchandiseFingerprint,
            new(full.Original.Currency, total, groups.AsReadOnly()),
            new ReadOnlyDictionary<Guid, long>(available), total);
        return true;
    }

    // Verify the native policy on its actual arithmetic scope, then reconstitute the complete
    // matched line attribution. Payable on consumed units is carried through without change.
    internal static bool TryRestore(CampaignSelectedMerchandiseScope full, CampaignSelectedMerchandiseScope residual,
        IReadOnlyList<CampaignRewardGoodsLine> calculated, long discount, long residualPost,
        ICampaignCompositionWorkBudget budget, CancellationToken token,
        out IReadOnlyList<CampaignRewardGoodsLine> lines, out long fullPost)
    {
        lines = []; fullPost = 0;
        if (!CampaignSelectedMerchandiseMoneyFence.TryApply(residual, residual.RemainingByLine, calculated,
            discount, residualPost, budget, token, out _, out _)
            || !CampaignRewardMath.TrySubtractMinor(full.TotalRemainingMinor, discount, out fullPost)) return false;
        var byLine = calculated.ToDictionary(l => l.LineId);
        var output = new List<CampaignRewardGoodsLine>();
        foreach (var group in full.Original.Groups)
            foreach (var line in group.Lines)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                budget.ChargePayload(96);
                var key = group.Key;
                var prior = full.RemainingByLine[line.LineId];
                var award = byLine.GetValueOrDefault(line.LineId);
                long amount = award?.DiscountMinor ?? 0;
                if (!CampaignRewardMath.TrySubtractMinor(prior, amount, out var after)) return false;
                output.Add(new(line.LineId, key.SellerId, key.Price.PriceId, key.OfferId, key.ProductId, key.Bundle,
                    key.QuantityPrecision, line.ScaledQuantity, discount == 0 ? 0 : award?.ConsumedQuantityScaled ?? 0,
                    line.BaseMinor, prior, amount, after));
            }
        CampaignCompositionInputFreeze.ChargeSort(output.Count, budget);
        lines = Array.AsReadOnly(output.OrderBy(l => l.LineId).ToArray());
        return true;
    }

    private static bool TryExactInteger(CampaignRewardFraction value, out long minor) =>
        CampaignRewardMath.TryRoundAward(value, out minor)
        && CampaignRewardFraction.TryCreate(minor, 1, out var integer) && value == integer;
}
