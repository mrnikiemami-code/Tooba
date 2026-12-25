using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Authoritative Offer sale-price comparison, in the same decimal currency units as the price owner.
/// Distinct from cart amount and history conditions. No conversion, rounding, or default amount.</summary>
public sealed record PromotionSalePriceOperands(string Operator, decimal Threshold, decimal? UpperThreshold, string Currency)
{
    /// <summary>Canonical unary threshold, or an inclusive ordered range, within the exact persisted precision.</summary>
    public bool IsValidFor(string currency) =>
        Currency is { Length: 3 } && Currency.All(c => c is >= 'A' and <= 'Z')
        && string.Equals(Currency, currency, StringComparison.Ordinal)
        && Operator is ("eq" or "ne" or "gt" or "gte" or "lt" or "lte" or "between")
        && ValidAmount(Threshold)
        && (Operator == "between"
            ? UpperThreshold is decimal upper && ValidAmount(upper) && upper >= Threshold
            : UpperThreshold is null);

    /// <summary>Reject invalid authored operands rather than normalizing an ambiguous condition.</summary>
    public void RequireValid(string currency)
    {
        if (!IsValidFor(currency)) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
    }

    /// <summary>Evaluate only against an authoritative amount in this predicate's currency.</summary>
    public bool Matches(decimal amount, string currency)
    {
        RequireValid(currency);
        if (amount < 0) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return Operator switch
        {
            "eq" => amount == Threshold,
            "ne" => amount != Threshold,
            "gt" => amount > Threshold,
            "gte" => amount >= Threshold,
            "lt" => amount < Threshold,
            "lte" => amount <= Threshold,
            "between" => amount >= Threshold && amount <= UpperThreshold!.Value,
            _ => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation),
        };
    }

    private static bool ValidAmount(decimal amount) => amount >= 0
        && amount <= PromotionScalarOperands.MaxStoredValue && decimal.Round(amount, 4) == amount;
}
