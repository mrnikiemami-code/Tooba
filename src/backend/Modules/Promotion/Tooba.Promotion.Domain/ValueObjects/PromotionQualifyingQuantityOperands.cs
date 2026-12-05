using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Quantity threshold applied only to units from a server-owned selected Product/Variant set.</summary>
public sealed record PromotionQualifyingQuantityOperands(string ReferenceKind, string Operator,
    decimal Value, decimal? UpperValue = null)
{
/// <summary>Promotion customer selection public member.</summary>
    public const decimal MaxValue = 999999999999999.9999m;

/// <summary>Promotion customer selection public member.</summary>
    public void RequireValid()
    {
        if (ReferenceKind is not ("product_id" or "variant_id")
            || Operator is not ("eq" or "neq" or "lt" or "lte" or "gt" or "gte" or "between")
            || Value <= 0 || Value > MaxValue || decimal.Round(Value, 4) != Value
            || (Operator == "between"
                ? UpperValue is not decimal upper || upper <= 0 || upper < Value || upper > MaxValue || decimal.Round(upper, 4) != upper
                : UpperValue is not null))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
    }
}
