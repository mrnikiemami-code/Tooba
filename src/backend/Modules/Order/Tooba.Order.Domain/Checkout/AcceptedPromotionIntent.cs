using System.Text.Json;
using Tooba.BuildingBlocks;

namespace Tooba.Order.Domain.Checkout;

/// <summary>
/// Immutable Order-owned acceptance of one Promotion plan. The serialized payload is the exact
/// server-produced accepted selection; caller-provided DTOs are never an authorization capability.
/// </summary>
public sealed class AcceptedPromotionIntent
{
    private AcceptedPromotionIntent() { }

    public Guid IntentId { get; private set; }
    public Guid OperationId { get; private set; }
    public Guid ClaimId { get; private set; }
    public Guid CheckoutId { get; private set; }
    public Guid CartId { get; private set; }
    public int CartVersion { get; private set; }
    public int IntentSchemaVersion { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid ActorUserId { get; private set; }
    public Guid StoreId { get; private set; }
    public string CommerceScope { get; private set; } = string.Empty;
    public string AcceptedPlanFingerprint { get; private set; } = string.Empty;
    public long PolicyVersion { get; private set; }
    public string AcceptedSelectionsJson { get; private set; } = string.Empty;
    public string Status { get; private set; } = "Accepted";
    public string? PromotionReserveReceiptJson { get; private set; }
    public string? PromotionReleaseReceiptJson { get; private set; }
    public string? LastFailureCode { get; private set; }
    public DateTimeOffset AcceptedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    /// <summary>Durable Order-owned veto against future checkout creation, never cleared.</summary>
    public DateTimeOffset? PromotionExpiryBarrierAt { get; private set; }
    public DateTimeOffset? PromotionLifecycleFencedAt { get; private set; }
    public DateTimeOffset? PromotionCheckoutCreatedAt { get; private set; }
    /// <summary>Immutable Order-owned explicit pre-checkout cancellation decision.</summary>
    // Separate immutable post-creation terminal event and receipt. Status retains the original reserve outcome.
    public Guid? PromotionPostCheckoutOperationId { get; private set; }
    public Guid? PromotionPostCheckoutEventId { get; private set; }
    public Guid? PromotionPostCheckoutOrderId { get; private set; }
    public DateTimeOffset? PromotionPostCheckoutAt { get; private set; }
    public string? PromotionPostCheckoutDecisionJson { get; private set; }
    public string? PromotionPostCheckoutReceiptJson { get; private set; }

    public Guid? PromotionPostCheckoutCompensationEventId { get; private set; }
    public DateTimeOffset? PromotionPostCheckoutCompensatedAt { get; private set; }
    public string? PromotionPostCheckoutCompensationReference { get; private set; }

    public Guid? PromotionCancelOperationId { get; private set; }
    public Guid? PromotionCancelEventId { get; private set; }
    public DateTimeOffset? PromotionCancelledAt { get; private set; }

    public static AcceptedPromotionIntent Create(Guid intentId, Guid operationId, Guid claimId,
        Guid checkoutId, Guid cartId, int cartVersion, int intentSchemaVersion,
        Guid customerId, Guid actorUserId, Guid storeId,
        string commerceScope, string acceptedPlanFingerprint, long policyVersion,
        string acceptedSelectionsJson, DateTimeOffset now)
    {
        if (intentId == Guid.Empty || operationId == Guid.Empty || claimId == Guid.Empty
            || checkoutId == Guid.Empty || cartId == Guid.Empty || cartVersion <= 0 || intentSchemaVersion <= 0
            || customerId == Guid.Empty || actorUserId == Guid.Empty || storeId == Guid.Empty || policyVersion <= 0
            || string.IsNullOrWhiteSpace(commerceScope) || commerceScope.Length > 256
            || string.IsNullOrWhiteSpace(acceptedPlanFingerprint) || acceptedPlanFingerprint.Length > 256
            || !IsJsonObject(acceptedSelectionsJson))
            throw new ContractOperationException("order.promotion_intent.invalid");

        return new AcceptedPromotionIntent
        {
            IntentId = intentId, OperationId = operationId, ClaimId = claimId,
            CheckoutId = checkoutId, CartId = cartId, CartVersion = cartVersion, IntentSchemaVersion = intentSchemaVersion,
            CustomerId = customerId, ActorUserId = actorUserId, StoreId = storeId, CommerceScope = commerceScope.Trim(),
            AcceptedPlanFingerprint = acceptedPlanFingerprint.Trim(), PolicyVersion = policyVersion,
            AcceptedSelectionsJson = acceptedSelectionsJson, Status = "Accepted",
            AcceptedAt = now, UpdatedAt = now
        };
    }

    public void MarkReservePending(DateTimeOffset now)
    {
        RequireStatus("Accepted");
        RequireMonotonicTime(now);
        Status = "ReservePending";
        UpdatedAt = now;
    }

    public void RecordReservedReceipt(string receiptJson, DateTimeOffset now)
    {
        RequireStatus("ReservePending");
        RequireMonotonicTime(now);
        if (!IsJsonObject(receiptJson))
            throw new ContractOperationException("order.promotion_intent.receipt.invalid");
        PromotionReserveReceiptJson = receiptJson;
        Status = "Reserved";
        LastFailureCode = null;
        UpdatedAt = now;
    }

    /// <summary>Only a durable finalized Promotion rejection can end this operation without a claim.</summary>
    public void RecordRejectedReceipt(string receiptJson, string rejectionCode, DateTimeOffset now)
    {
        RequireStatus("ReservePending");
        RequireMonotonicTime(now);
        if (!IsJsonObject(receiptJson) || string.IsNullOrWhiteSpace(rejectionCode) || rejectionCode.Length > 128)
            throw new ContractOperationException("order.promotion_intent.receipt.invalid");
        PromotionReserveReceiptJson = receiptJson;
        LastFailureCode = rejectionCode;
        Status = "Rejected";
        UpdatedAt = now;
    }

    public void MarkCompensationPending(string failureCode, DateTimeOffset now)
    {
        if (Status is not ("Reserved" or "CompensationPending") || PromotionReserveReceiptJson is null)
            throw new ContractOperationException("order.promotion_intent.transition.invalid");
        RequireMonotonicTime(now);
        LastFailureCode = string.IsNullOrWhiteSpace(failureCode) ? "order.checkout.failed" : failureCode.Trim();
        Status = "CompensationPending";
        UpdatedAt = now;
    }

    public void MarkReleased(string receiptJson, DateTimeOffset now)
    {
        RequireStatus("CompensationPending");
        RequireMonotonicTime(now);
        if (!IsJsonObject(receiptJson))
            throw new ContractOperationException("order.promotion_intent.receipt.invalid");
        PromotionReleaseReceiptJson = receiptJson;
        Status = "Released";
        UpdatedAt = now;
    }

    private void RequireMonotonicTime(DateTimeOffset now)
    {
        if (now < UpdatedAt)
            throw new ContractOperationException("order.promotion_intent.updated_at_regressed");
    }

    private static bool IsJsonObject(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 32768)
            return false;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private void RequireStatus(string expected)
    {
        if (!string.Equals(Status, expected, StringComparison.Ordinal))
            throw new ContractOperationException("order.promotion_intent.transition.invalid");
    }
}
