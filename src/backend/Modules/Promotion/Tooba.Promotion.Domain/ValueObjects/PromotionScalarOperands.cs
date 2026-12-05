using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Closed, typed authoring operands for COND-08–14 and COND-18. Not an evaluator.</summary>
public sealed record PromotionScalarOperands(string Fact, string Operator, Guid? SellerId = null,
    decimal? Value = null, decimal? UpperValue = null, string? Currency = null, string? Unit = null,
    string? HistoryWindow = null, int? WindowDays = null, DateOnly? DateFrom = null, DateOnly? DateTo = null,
    TimeOnly? TimeFrom = null, TimeOnly? TimeTo = null)
{
/// <summary>Promotion customer selection public member.</summary>
    public const decimal MaxStoredValue = 999999999999999.9999m;

/// <summary>Promotion customer selection public member.</summary>
    public string RequireValid()
    {
        if (SellerId == Guid.Empty) Reject();
        if (Fact == "clock_range")
        {
            if (Operator != "between" || SellerId is not null || Value is not null || UpperValue is not null
                || Currency is not null || Unit is not null || HasHistory()
                || TimeFrom is null || TimeTo is null || TimeFrom.Value.Ticks % TimeSpan.TicksPerMinute != 0
                || TimeTo.Value.Ticks % TimeSpan.TicksPerMinute != 0) Reject();
            // Same-time and overnight are preserved; runtime boundary semantics are deliberately not decided here.
            return "time";
        }
        if (TimeFrom is not null || TimeTo is not null) Reject();
        if (Fact == "first_purchase")
        {
            if (Operator != "exists" || Value is not null || UpperValue is not null || Currency is not null
                || Unit is not null || HasHistory()) Reject();
            return "history";
        }

        bool history = Fact is "history_order_count" or "history_purchase_amount";
        bool money = Fact is "history_purchase_amount" or "cart_amount";
        bool whole = Fact is "history_order_count" or "cart_line_count";
        if (!history && Fact is not ("cart_amount" or "cart_line_count" or "cart_quantity" or "cart_weight")) Reject();
        if (Operator is not ("eq" or "neq" or "lt" or "lte" or "gt" or "gte" or "between")
            || !ValidNumber(Value, whole) || (Operator == "between"
                ? !ValidNumber(UpperValue, whole) || UpperValue < Value : UpperValue is not null)) Reject();
        if (money ? Currency is null || Currency.Length != 3 || Currency.Any(c => c is < 'A' or > 'Z')
                  : Currency is not null) Reject();
        if (Fact == "cart_weight" ? Unit is not ("g" or "kg") : Unit is not null) Reject();
        if (history)
        {
            bool validWindow = HistoryWindow switch
            {
                "all" => WindowDays is null && DateFrom is null && DateTo is null,
                "days" => WindowDays is > 0 && DateFrom is null && DateTo is null,
                "dates" => WindowDays is null && DateFrom is not null && DateTo is not null && DateFrom <= DateTo,
                _ => false
            };
            if (!validWindow) Reject();
        }
        else if (HasHistory()) Reject();
        return history ? "history" : "money";
    }

    private bool HasHistory() => HistoryWindow is not null || WindowDays is not null || DateFrom is not null || DateTo is not null;

    private static bool ValidNumber(decimal? value, bool whole) =>
        value is decimal n && n >= 0 && n <= MaxStoredValue && decimal.Round(n, whole ? 0 : 4) == n;

    private static void Reject() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
