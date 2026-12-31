using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Compares only existing selected arithmetic and actual schema0 capture. No evaluator, I/O,
/// financial grant or fallback. Linear in the paid lines, publications and selected awards.</summary>
public static class CampaignPromotionShadowPolicy
{
    /// <summary>Return a typed unavailable shadow comparison.</summary>
    public static PromotionShadowAssessment Unavailable(PromotionShadowReason reason) =>
        new(PromotionShadowStatus.NotComparable, reason);

    /// <summary>Compare the accepted plan with the captured legacy results.</summary>
    public static PromotionShadowAssessment Compare(CampaignLegacyShadowCapture? legacy,
        CampaignAcceptedPlanReceipt receipt, CampaignSelectedCompositionEvidence evidence,
        CampaignAcceptedOwnerEvidence owner, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (legacy?.Lines is null || receipt is not { Revalidated: true } || owner?.Header != receipt.Header
            || evidence?.Basis is null || receipt.Winner.CandidateIds is not { Count: 1 })
            return Unavailable(PromotionShadowReason.MissingVerifiedFacts);

        var basis = evidence.Basis;
        var shipping = receipt.Winner.Calculation.Calculation.Calculation.ShippingPhase;
        if (legacy.Header != receipt.Header || legacy.EvaluatedAt != owner.EvaluatedAt
            || legacy.InvocationBaselineFingerprint != owner.InvocationBaselineFingerprint
            || legacy.InvocationBaselineFingerprint != receipt.Winner.InvocationBaselineFingerprint
            || legacy.PaidMaterialFingerprint != basis.StableMaterialFingerprint
            || legacy.OriginalShippingMinor != shipping.OriginalShippingMinor
            || basis.CartId != receipt.Header.CartId || basis.CartVersion != receipt.Header.CartVersion)
            return Unavailable(PromotionShadowReason.BaselineMismatch);

        return CompareCore(legacy.Lines, legacy.OriginalShippingMinor, receipt.Winner, evidence,
            owner.Publications, budget, token);
    }

    /// <summary>Compare the calculated proposal with captured legacy quote results.</summary>
    public static PromotionShadowAssessment CompareProposal(CampaignLegacyQuoteShadowCapture? legacy,
        CampaignQuoteCalculation calculated, CampaignSelectedCompositionEvidence evidence, CampaignQuoteOwnerEvidence owner,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (legacy?.Lines is null || calculated.Status != CampaignCompositionStatus.Evaluated
            || calculated.Selection?.WinnerReceipt is not { CandidateIds: { Count: 1 }, HasGrant: true } winner
            || evidence?.Basis is not { } basis || owner?.Window is not { } window)
            return Unavailable(PromotionShadowReason.MissingVerifiedFacts);
        var shipping = winner.Calculation.Calculation.Calculation.ShippingPhase;
        if (legacy.Window != window || legacy.Subject != owner.Subject || legacy.RequestFingerprint != owner.RequestFingerprint
            || legacy.EvaluatedAt != basis.EvaluatedAt || legacy.InvocationBaselineFingerprint != owner.InvocationBaselineFingerprint
            || legacy.InvocationBaselineFingerprint != winner.InvocationBaselineFingerprint
            || legacy.PaidMaterialFingerprint != basis.StableMaterialFingerprint
            || legacy.OriginalShippingMinor != shipping.OriginalShippingMinor
            || basis.Scope != window.Scope || basis.CartId != window.CartId || basis.CartVersion != window.CartVersion)
            return Unavailable(PromotionShadowReason.BaselineMismatch);
        return CompareCore(legacy.Lines, legacy.OriginalShippingMinor, winner, evidence, owner.Publications, budget, token);
    }

    private static PromotionShadowAssessment CompareCore(IReadOnlyList<CampaignLegacyShadowLine> lines, long originalShippingMinor,
        CampaignSelectedPlanMaterialReceipt winner, CampaignSelectedCompositionEvidence evidence,
        IReadOnlyList<CampaignAcceptedPublication> publications, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var basis = evidence.Basis;
        var selectedId = winner.CandidateIds[0];
        var stage = winner.Calculation.Calculation.Calculation;
        var shipping = stage.ShippingPhase;
        var goods = shipping.GiftPhase.Merchandise;
        try
        {
            budget.ChargeWork((long)lines.Count + publications.Count + basis.Money.Groups.Count);
            budget.ChargePayload(128L * lines.Count);
            var matched = publications.Where(p => p.Revision.CampaignId == selectedId.CampaignId
                && p.Revision.RevisionId == selectedId.RevisionId).Take(2).ToArray();
            if (matched.Length != 1 || matched[0].Revision.PromotionId == Guid.Empty)
                return Unavailable(PromotionShadowReason.MissingVerifiedFacts);
            var promotion = matched[0].Revision.PromotionId;
            var legacyByLine = new Dictionary<Guid, CampaignLegacyShadowLine>();
            foreach (var line in lines)
            {
                token.ThrowIfCancellationRequested();
                if (line is null || line.LineId == Guid.Empty || line.SellerId == Guid.Empty || line.PriceId == Guid.Empty
                    || line.ScaledQuantity <= 0 || line.OriginalMinor < 0 || line.DiscountMinor < 0
                    || line.DiscountMinor > line.OriginalMinor || line.RemainingMinor != line.OriginalMinor - line.DiscountMinor
                    || line.AppliedPromotionIds is null || !legacyByLine.TryAdd(line.LineId, line))
                    return Unavailable(PromotionShadowReason.InvalidCapture);
                budget.ChargeWork(line.AppliedPromotionIds.Count);
                budget.ChargePayload(16L * line.AppliedPromotionIds.Count);
                if (line.AppliedPromotionIds.Any(id => id == Guid.Empty)
                    || line.AppliedPromotionIds.Distinct().Count() != line.AppliedPromotionIds.Count
                    || (line.DiscountMinor > 0) != (line.AppliedPromotionIds.Count > 0))
                    return Unavailable(PromotionShadowReason.InvalidCapture);
            }

            var differences = PromotionShadowDifferences.None;
            var legacyDecisions = new HashSet<Guid>();
            long legacyNet = 0;
            var count = 0;
            foreach (var group in basis.Money.Groups)
            {
                budget.ChargeWork(group.Lines.Count);
                foreach (var paid in group.Lines)
                {
                    token.ThrowIfCancellationRequested();
                    count++;
                    if (!legacyByLine.Remove(paid.LineId, out var line) || line.SellerId != group.Key.SellerId
                        || line.PriceId != group.Key.Price.PriceId || line.ScaledQuantity != paid.ScaledQuantity
                        || line.OriginalMinor != paid.BaseMinor || !goods.RemainingByLine.TryGetValue(paid.LineId, out var net)
                        || net < 0 || net > paid.BaseMinor)
                        return Unavailable(PromotionShadowReason.BaselineMismatch);
                    legacyNet = checked(legacyNet + line.RemainingMinor);
                    legacyDecisions.UnionWith(line.AppliedPromotionIds);
                    if (line.RemainingMinor != net) differences |= PromotionShadowDifferences.Amount;
                    var positive = net < paid.BaseMinor;
                    if (positive ? line.AppliedPromotionIds.Count != 1 || line.AppliedPromotionIds[0] != promotion
                        : line.AppliedPromotionIds.Count != 0)
                        differences |= PromotionShadowDifferences.LineAttribution;
                    if (line.HasRejection) differences |= PromotionShadowDifferences.LegacyRejection;
                }
            }
            if (legacyByLine.Count != 0 || count != goods.RemainingByLine.Count)
                return Unavailable(PromotionShadowReason.BaselineMismatch);
            if (!legacyDecisions.SetEquals([promotion])) differences |= PromotionShadowDifferences.Decision;
            if (checked(legacyNet + originalShippingMinor) != winner.RemainingDirectPayableMinor)
                differences |= PromotionShadowDifferences.Amount;
            if (shipping.OriginalShippingMinor != shipping.RemainingShippingMinor
                || shipping.GiftPhase.Gifts.Count != 0 || stage.Deferred.Count != 0)
                differences |= PromotionShadowDifferences.AdditionalRewardDimension;
            // Schema0 has no exact funding/reversal material. 'Compared' is not a parity certificate.
            return new(PromotionShadowStatus.Compared, PromotionShadowReason.None, differences);
        }
        catch (CampaignCompositionBudgetExceededException) { return Unavailable(PromotionShadowReason.ResourceLimit); }
        catch (OverflowException) { return Unavailable(PromotionShadowReason.InvalidCapture); }
    }
}
