using System.Collections.ObjectModel;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>One diagnostic cash recalculation and its reconciled remaining merchandise map.
/// Not a selected-plan fence, resource claim, order cap or economic approval.</summary>
public sealed record CampaignSelectedCashRecalculation(CampaignRewardGoodsProposal Proposal,
    IReadOnlyDictionary<Guid, long> RemainingByLine, long TotalRemainingMinor);

/// <summary>Selected arithmetic building blocks. No policy defaults or full alternative
/// emitted here: S14 still needs exact slice overlap, order cap, all families and owner gates.</summary>
public static class CampaignSelectedMerchandiseCalculator
{
    /// <summary>Start every alternative from the same whole partition, not an independent campaign subtotal.</summary>
    public static IReadOnlyDictionary<Guid, long> InitialRemaining(CampaignSelectedMerchandiseBasis basis,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var rows = new Dictionary<Guid, long>();
        foreach (var group in basis.Money.Groups)
            foreach (var line in group.Lines)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                budget.ChargePayload(32);
                rows.Add(line.LineId, line.BaseMinor);
            }
        return new ReadOnlyDictionary<Guid, long>(rows);
    }

    /// <summary>Project the candidate's exact matched lines from the frozen whole-cart accounting.
    /// Original line allocations are conserved even when independently rounding the subset differs.</summary>
    public static bool TryProject(CampaignSelectedMerchandiseBasis basis, CampaignCompositionCandidate candidate,
        IReadOnlyDictionary<Guid, long> wholeRemaining, ICampaignCompositionWorkBudget budget, CancellationToken token,
        out CampaignSelectedMerchandiseScope? scope)
    {
        token.ThrowIfCancellationRequested();
        scope = null;
        if (basis is null || candidate is null || candidate.Id is not { } id || id.CampaignId == Guid.Empty
            || id.RevisionId == Guid.Empty || candidate.CommercialRevision <= 0
            || !CampaignCanonicalWriter.IsFingerprint(candidate.TermsFingerprint)
            || candidate.Currency != basis.Money.Currency || candidate.SellerPartyId == Guid.Empty
            || candidate.MatchedLineIds is not { Count: > 0 } || candidate.AuthorizedPaidSellers is not { Count: > 0 }
            || wholeRemaining is null) return false;
        budget.ChargeWork((long)candidate.MatchedLineIds.Count + candidate.AuthorizedPaidSellers.Count);
        budget.ChargePayload(32L * ((long)candidate.MatchedLineIds.Count + candidate.AuthorizedPaidSellers.Count));
        var matched = candidate.MatchedLineIds.ToHashSet();
        var sellers = candidate.AuthorizedPaidSellers.ToHashSet();
        if (matched.Count != candidate.MatchedLineIds.Count || matched.Contains(Guid.Empty)
            || sellers.Count != candidate.AuthorizedPaidSellers.Count || sellers.Contains(Guid.Empty)) return false;

        var foundSellers = new HashSet<Guid>();
        var selectedRemaining = new Dictionary<Guid, long>();
        var groups = new List<CampaignRewardPaidMoneyGroup>();
        long originalTotal = 0, selectedTotal = 0;
        int lineCount = 0;
        foreach (var group in basis.Money.Groups)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            var selected = new List<CampaignRewardPaidMoneyLine>();
            long groupQty = 0, groupBase = 0;
            foreach (var line in group.Lines)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                lineCount++;
                // An unknown or missing amount anywhere in the partition cannot become a zero.
                if (!wholeRemaining.TryGetValue(line.LineId, out var remaining)
                    || !CampaignRewardMath.IsMinor(remaining) || remaining > line.BaseMinor) return false;
                if (!matched.Contains(line.LineId)) continue;
                var seller = group.Key.SellerId;
                if (!sellers.Contains(seller) || candidate.SellerPartyId is Guid owner && owner != seller
                    || !selectedRemaining.TryAdd(line.LineId, remaining)
                    || !CampaignRewardMath.TryAddMinor(groupQty, line.ScaledQuantity, out groupQty)
                    || !CampaignRewardMath.TryAddMinor(groupBase, line.BaseMinor, out groupBase)
                    || !CampaignRewardMath.TryAddMinor(selectedTotal, remaining, out selectedTotal)) return false;
                budget.ChargePayload(96);
                foundSellers.Add(seller);
                selected.Add(line);
            }
            if (selected.Count == 0) continue;
            if (!CampaignRewardMath.TryExtended(group.Key.UnitMinor, groupQty, group.Key.QuantityPrecision, out var exact)
                || !CampaignRewardMath.TryAddMinor(originalTotal, groupBase, out originalTotal)) return false;
            // Preserve actual allocated money. Do NOT quantize the subset or infer a new unit price.
            groups.Add(new(group.Key, groupQty, exact, groupBase, selected.AsReadOnly(), group.OwnerBaseRounding));
        }
        if (lineCount != wholeRemaining.Count || selectedRemaining.Count != matched.Count
            || !foundSellers.SetEquals(sellers)) return false;
        var original = new CampaignRewardPaidMoneyBasis(basis.Money.Currency, originalTotal, groups.AsReadOnly());
        scope = new(candidate.Id, basis.MerchandiseFingerprint, original,
            new ReadOnlyDictionary<Guid, long>(selectedRemaining), selectedTotal);
        return true;
    }

    /// <summary>Use existing S13 cash policy on the exact admitted scope and current line amounts.
    /// This adapter only reconciles money; it MUST NOT decide overlap, caps across benefits,
    /// commitment fingerprints or grant a winner. Quantity evidence remains diagnostic.</summary>
    public static bool TryRecalculateCash(CampaignSelectedMerchandiseBasis basis, CampaignCompositionCandidate candidate,
        BenefitInput benefit, IReadOnlyDictionary<Guid, long> wholeRemaining, ICampaignCompositionWorkBudget budget,
        CancellationToken token, out CampaignSelectedCashRecalculation? result)
    {
        token.ThrowIfCancellationRequested();
        result = null;
        if (basis is null || candidate is null || benefit is null || wholeRemaining is null
            || candidate.BenefitIds is null || !CampaignRewardGoodsPolicy.Supports(benefit)) return false;
        budget.ChargeWork(candidate.BenefitIds.Count);
        if (!candidate.BenefitIds.Contains(benefit.BenefitId)) return false;
        // Snapshot once; no mid-calculation drift in remaining balances.
        budget.ChargeWork(wholeRemaining.Count);
        budget.ChargePayload(40L * wholeRemaining.Count);
        var frozen = new Dictionary<Guid, long>(wholeRemaining);
        if (!TryProject(basis, candidate, frozen, budget, token, out var scope) || scope is null) return false;
        var n = candidate.MatchedLineIds.Count;
        // Canonical S13 arithmetic includes weighted allocations and combination membership.
        budget.ChargeProduct(n, 12L * (1 + (int)Math.Ceiling(Math.Log2(n))));
        budget.ChargeProduct(n, benefit.CombinationItems?.Count ?? 0);
        var proposal = CampaignRewardGoodsPolicy.Calculate(benefit, scope.Original,
            scope.RemainingByLine.Keys.ToArray(), candidate.SellerPartyId, scope.RemainingByLine);
        token.ThrowIfCancellationRequested();
        if (proposal.BenefitId != benefit.BenefitId
            || proposal.Status is not (CampaignRewardGoodsStatus.Calculated or CampaignRewardGoodsStatus.NoAward)
            || proposal.Calculation is not { } calc || calc.Currency != basis.Money.Currency.Code
            || calc.CurrencyScale != basis.Money.Currency.Scale || calc.OriginalEligibleBaseMinor != scope.Original.TotalMinor
            || calc.PreBenefitMinor != scope.TotalRemainingMinor || calc.Lines.Count != n
            || (proposal.Status == CampaignRewardGoodsStatus.NoAward) != (calc.DiscountMinor == 0)
            || !CampaignRewardMath.TrySubtractMinor(calc.PreBenefitMinor, calc.DiscountMinor, out var post)
            || post != calc.PostBenefitMinor) return false;
        var expected = new Dictionary<Guid, (CampaignRewardPaidGroupKey Key, CampaignRewardPaidMoneyLine Line)>();
        foreach (var group in scope.Original.Groups)
            foreach (var line in group.Lines)
                expected.Add(line.LineId, (group.Key, line));
        if (!CampaignRewardMath.TrySumMinor(frozen.Values, out var priorTotal)) return false;
        long discount = 0, after = 0;
        foreach (var row in calc.Lines)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            if (!expected.Remove(row.LineId, out var match) || row.SellerId != match.Key.SellerId
                || row.PriceId != match.Key.Price.PriceId || row.OfferId != match.Key.OfferId
                || row.ProductId != match.Key.ProductId || row.Bundle != match.Key.Bundle
                || row.QuantityPrecision != match.Key.QuantityPrecision || row.MatchedQuantityScaled != match.Line.ScaledQuantity
                || row.ConsumedQuantityScaled < 0 || row.ConsumedQuantityScaled > match.Line.ScaledQuantity
                || (row.ConsumedQuantityScaled == 0 && row.DiscountMinor != 0)
                || row.OriginalBaseMinor != match.Line.BaseMinor || row.PreBenefitMinor != frozen[row.LineId]
                || !CampaignRewardMath.TrySubtractMinor(row.PreBenefitMinor, row.DiscountMinor, out var remaining)
                || remaining != row.RemainingMinor || !CampaignRewardMath.TryAddMinor(discount, row.DiscountMinor, out discount)
                || !CampaignRewardMath.TryAddMinor(after, remaining, out after)) return false;
            frozen[row.LineId] = remaining;
        }
        if (expected.Count != 0 || discount != calc.DiscountMinor || after != calc.PostBenefitMinor
            || !CampaignRewardMath.TrySumMinor(frozen.Values, out var total)
            || !CampaignRewardMath.TrySubtractMinor(priorTotal, discount, out var conserved) || total != conserved)
            return false;
        result = new(proposal, new ReadOnlyDictionary<Guid, long>(frozen), total);
        return true;
    }
}
