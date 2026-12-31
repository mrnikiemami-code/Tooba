using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Canonical construction of explicit policy snapshots. This validates material only;
/// a snapshot is current only when matched to an independently resolved approved identity.</summary>
public static class CampaignCompositionPolicySnapshotFactory
{
    /// <summary>تصویر معتبر و تغییرناپذیر سیاست را با اثر انگشت قطعی ایجاد می‌کند.</summary>
    public static CampaignCompositionPolicySnapshot Create(long version, CampaignPolicyScope scope,
        string approvalReference, DateTimeOffset effectiveFrom, DateTimeOffset effectiveTo,
        CampaignCompositionRules rules, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (version <= 0 || scope is null || !scope.IsValid || string.IsNullOrWhiteSpace(approvalReference)
            || effectiveFrom >= effectiveTo || rules is null || rules.MaximumStack <= 0 || rules.PayableFloorMinor < 0
            || rules.CompetitionScope != CampaignCompetitionScope.CurrencyPartition
            || !CampaignCompositionSelectionPolicy.Valid(rules)
            || rules.Tie != CampaignCompositionTie.BlockDifferentCommitments
            || rules.PricePrecedence != CampaignPricePrecedence.SetPriceFirst
            || rules.Overlap != CampaignOverlapRule.DisallowSharedQuantity
            || !Enum.IsDefined(rules.ResidualQuantity) || !Enum.IsDefined(rules.TierConsumption)
            || !Enum.IsDefined(rules.GiftConsumption) || !Enum.IsDefined(rules.CreditOrderCap) || !Enum.IsDefined(rules.DirectOrderCap)
            || rules.MerchandiseOrder is not { Count: 3 })
            CampaignCanonicalWriter.Invalid();

        budget.ChargeWork(3);
        var ordered = rules.MerchandiseOrder.Take(4).ToArray();
        if (ordered.Length != 3 || ordered.Distinct().Count() != 3
            || ordered.Any(x => x is not (CampaignDiscountFamily.Percentage or CampaignDiscountFamily.Fixed or CampaignDiscountFamily.Tier)))
            CampaignCanonicalWriter.Invalid();
        var frozen = rules with { MerchandiseOrder = Array.AsReadOnly(ordered) };

        // Old approvals keep their exact encoding. An explicit new rule uses a new domain
        // so it cannot inherit the fingerprint or gate evidence of an older approval.
        bool extended = frozen.ResidualQuantity != CampaignResidualQuantityRule.Unspecified
            || frozen.TierConsumption != CampaignTierConsumptionRule.Unspecified;
        bool giftExtended = frozen.GiftConsumption != CampaignGiftConsumptionRule.Unspecified;
        bool creditExtended = frozen.CreditOrderCap != CampaignCreditOrderCapRule.Unspecified;
        bool directExtended = frozen.DirectOrderCap != CampaignDirectOrderCapRule.Unspecified;
        bool selectionExtended = frozen.Priority == CampaignCompositionPriority.ExplicitOwnerOrder;
        using var writer = new CampaignCanonicalWriter(selectionExtended ? "tooba.promotion.policy.selection.v6" : directExtended ? "tooba.promotion.policy.direct-cap.v5" : creditExtended ? "tooba.promotion.policy.credit-cap.v4" : giftExtended ? "tooba.promotion.policy.gift.v3"
            : extended ? "tooba.promotion.policy.residual.v2" : "tooba.promotion.policy", budget, token);
        writer.Number(version);
        writer.Scope(scope);
        writer.Text(approvalReference);
        writer.Time(effectiveFrom);
        writer.Time(effectiveTo);
        writer.Number((int)frozen.CompetitionScope);
        writer.Number(frozen.MaximumStack);
        writer.Number((int)frozen.Objective);
        writer.Number((int)frozen.Priority);
        writer.Number((int)frozen.Tie);
        writer.Number((int)frozen.PricePrecedence);
        writer.Number((int)frozen.Overlap);
        writer.Number(frozen.PayableFloorMinor);
        writer.OrderedCount(ordered.Length);
        foreach (var family in ordered) writer.Number((int)family);
        if (extended || giftExtended || creditExtended || directExtended || selectionExtended)
        {
            writer.Number((int)frozen.ResidualQuantity);
            writer.Number((int)frozen.TierConsumption);
        }
        if (giftExtended || creditExtended || directExtended || selectionExtended) writer.Number((int)frozen.GiftConsumption);
        if (creditExtended || directExtended || selectionExtended) writer.Number((int)frozen.CreditOrderCap);
        if (directExtended || selectionExtended) writer.Number((int)frozen.DirectOrderCap);
        return new(version, scope, approvalReference, effectiveFrom, effectiveTo, frozen, writer.Complete());
    }
}
