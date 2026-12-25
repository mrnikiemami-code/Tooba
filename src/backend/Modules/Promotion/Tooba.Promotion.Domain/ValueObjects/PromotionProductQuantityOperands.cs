using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>One exact minimum quantity for one distinct eligible product, not an Offer.</summary>
public sealed record PromotionProductQuantity(Guid ProductId, int RequiredQuantity);

/// <summary>Fixed AND / greater-than-or-equal semantics; this is not the legacy aggregate predicate.</summary>
public sealed record PromotionProductQuantityOperands(IReadOnlyList<PromotionProductQuantity> Rows)
{
    /// <summary>Owner-approved maximum distinct products.</summary>
    public const int MaximumProducts = 40;

    /// <summary>Validate nonempty unique positive operands.</summary>
    public void RequireValid()
    {
        if (Rows is null || Rows.Count is < 1 or > MaximumProducts
            || Rows.Any(x => x is null || x.ProductId == Guid.Empty || x.RequiredQuantity < 1)
            || Rows.Select(x => x.ProductId).Distinct().Count() != Rows.Count)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
    }

    /// <summary>Require the complete authoritative distinct product population, not a partial page.</summary>
    public void RequireExactProducts(bool complete, IReadOnlyList<Guid> eligibleProductIds)
    {
        RequireValid();
        if (!complete || eligibleProductIds is null || eligibleProductIds.Count != Rows.Count
            || eligibleProductIds.Any(x => x == Guid.Empty)
            || eligibleProductIds.Distinct().Count() != eligibleProductIds.Count
            || !Rows.Select(x => x.ProductId).ToHashSet().SetEquals(eligibleProductIds))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
    }
}
