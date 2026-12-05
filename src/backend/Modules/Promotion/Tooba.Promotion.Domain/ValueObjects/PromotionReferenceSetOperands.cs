using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Small reference sets only; large product/offer/variant sets use durable membership rows.</summary>
public sealed record PromotionReferenceSetOperands(string Fact, string Operator, string[]? Codes = null,
    Guid[]? PaymentMethodIds = null, Guid? SellerId = null)
{
/// <summary>Promotion customer selection public member.</summary>
    public const int MaxReferences = 200;

/// <summary>Promotion customer selection public member.</summary>
    public string RequireValid()
    {
        if (Operator is not ("eq" or "neq" or "in" or "not_in") || SellerId == Guid.Empty
            || (SellerId is not null && Fact != "shipping_method")) Reject();
        var count = Fact == "payment_method" ? PaymentMethodIds?.Length ?? 0 : Codes?.Length ?? 0;
        if (count is < 1 or > MaxReferences || ((Operator is "eq" or "neq") && count != 1)) Reject();
        if (Fact == "payment_method")
        {
            if (Codes is not null || PaymentMethodIds is null || PaymentMethodIds.Any(x => x == Guid.Empty)
                || PaymentMethodIds.Distinct().Count() != count) Reject();
            return "payment_set";
        }
        if (PaymentMethodIds is not null || Codes is null || Codes.Any(x => string.IsNullOrWhiteSpace(x)
            || x.Length > 32 || x.Trim() != x) || Codes.Distinct(StringComparer.Ordinal).Count() != count) Reject();
        if (Fact == "weekday" && (count > 7 || Codes!.Any(x => x is not ("sat" or "sun" or "mon" or "tue" or "wed" or "thu" or "fri")))) Reject();
        if (Fact == "currency" && Codes!.Any(x => x.Length != 3 || x.Any(c => c is < 'A' or > 'Z'))) Reject();
        if (Fact == "market" && Codes!.Any(x => x.Length > 16)) Reject();
        return Fact switch
        {
            "market" or "currency" => "context_set",
            "shipping_method" => "logistics_set",
            "weekday" => "weekday_set",
            _ => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation)
        };
    }

    private static void Reject() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
