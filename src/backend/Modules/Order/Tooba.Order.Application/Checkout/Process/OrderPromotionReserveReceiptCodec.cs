using System.Text.Json;
using System.Text.Json.Serialization;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Domain.Checkout;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Order.Application.Checkout.Process;

/// <summary>Persist/recover exact reserve result with the accepted immutable Order identity.</summary>
internal static class OrderPromotionReserveReceiptCodec
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 8, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, PropertyNameCaseInsensitive = false
    };

    internal static bool Matches(AcceptedPromotionIntent intent, OrderPromotionAcceptedMaterial material,
        OrderPromotionReserveReceipt? receipt, bool rejected)
    {
        if (receipt is null || receipt.OperationId != intent.OperationId || receipt.ClaimId != intent.ClaimId) return false;
        return rejected
            ? receipt.CheckoutId is null && receipt.ClaimVersion is null && receipt.ExpiresAt is null && receipt.EventId is null
                && PromotionErrorCodes.IsFinalReserveRejection(receipt.RejectionCode)
            : receipt.CheckoutId == intent.CheckoutId && receipt.ClaimVersion == 1
                && receipt.ExpiresAt == material.ValidUntil && receipt.EventId is Guid evt && evt != Guid.Empty
                && receipt.RejectionCode is null;
    }

    internal static OrderPromotionReserveReceipt? DecodeOriginalReservation(AcceptedPromotionIntent intent,
        OrderPromotionAcceptedMaterial material)
    {
        if (intent.Status is not ("Reserved" or "CompensationPending" or "Released")
            || intent.PromotionReserveReceiptJson is not { Length: > 0 and <= 4096 }) return null;
        try
        {
            var value = JsonSerializer.Deserialize<OrderPromotionReserveReceipt>(intent.PromotionReserveReceiptJson, Json);
            return Matches(intent, material, value, false) ? value : null;
        }
        catch (JsonException) { return null; }
    }

    internal static string Encode(OrderPromotionReserveReceipt receipt) => JsonSerializer.Serialize(receipt, Json);

    internal static OrderPromotionReserveReceipt? Decode(AcceptedPromotionIntent intent, OrderPromotionAcceptedMaterial material)
    {
        if (intent.Status is not ("Reserved" or "Rejected") || intent.PromotionReserveReceiptJson is not { Length: > 0 and <= 4096 })
            return null;
        try
        {
            var receipt = JsonSerializer.Deserialize<OrderPromotionReserveReceipt>(intent.PromotionReserveReceiptJson, Json);
            return Matches(intent, material, receipt, intent.Status == "Rejected")
                && (intent.Status != "Rejected" || receipt!.RejectionCode == intent.LastFailureCode) ? receipt : null;
        }
        catch (JsonException) { return null; }
    }
}
