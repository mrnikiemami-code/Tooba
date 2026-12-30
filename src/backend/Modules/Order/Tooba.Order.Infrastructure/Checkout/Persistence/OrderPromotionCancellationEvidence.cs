using System.Text.Json;
using System.Text.Json.Serialization;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Domain.Checkout;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Never reconstruct a terminal permission from a reserve receipt or a failure code.
/// Only the immutable primary cancellation decision is authority.</summary>
internal static class OrderPromotionCancellationEvidence
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 8, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, PropertyNameCaseInsensitive = false
    };

    internal static string Encode(OrderPromotionReleasedReceipt receipt) => JsonSerializer.Serialize(receipt, Json);

    internal static OrderPromotionCancellationDecision? Read(AcceptedPromotionIntent row)
    {
        if (row.Status is not ("CompensationPending" or "Released") || row.PromotionLifecycleFencedAt is null
            || row.PromotionCheckoutCreatedAt is not null || row.PromotionExpiryBarrierAt is not null
            || row.PromotionCancelOperationId is not Guid operation || operation == Guid.Empty || operation == row.OperationId
            || row.PromotionCancelEventId is not Guid evt || evt == Guid.Empty
            || row.PromotionCancelledAt is not DateTimeOffset at || at < row.PromotionLifecycleFencedAt.Value
            || AcceptedPromotionIntentMaterialCodec.Decode(row) is not { } material
            || AcceptedPromotionIntentMaterialCodec.ReadOriginalReservedReceipt(row, material)
                is not { ClaimVersion: 1, ExpiresAt: DateTimeOffset expiry })
            return null;
        var decision = new OrderPromotionCancellationDecision(new(row.OperationId, row.IntentId, row.ClaimId,
            row.CheckoutId, row.CartId), material.Scope, row.ActorUserId, row.CustomerId, operation, evt, expiry, at);
        if (row.Status == "CompensationPending")
            return row.PromotionReleaseReceiptJson is null ? decision : null;
        if (row.PromotionReleaseReceiptJson is not { Length: > 0 and <= 4096 } json) return null;
        try
        {
            var receipt = JsonSerializer.Deserialize<OrderPromotionReleasedReceipt>(json, Json);
            return decision.Matches(receipt) ? decision with { Receipt = receipt } : null;
        }
        catch (JsonException) { return null; }
    }
}
