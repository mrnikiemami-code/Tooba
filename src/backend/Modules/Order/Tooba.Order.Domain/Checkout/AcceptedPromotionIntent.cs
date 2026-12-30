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

    /// <summary>شناسه تغییرناپذیر intent پذیرفته‌شده.</summary>
    public Guid IntentId { get; private set; }
    /// <summary>شناسه یک عملیات ثابت برای تکرار و بازیابی.</summary>
    public Guid OperationId { get; private set; }
    /// <summary>شناسه تعهد مرتبط پروموشن.</summary>
    public Guid ClaimId { get; private set; }
    /// <summary>شناسه Checkout مالک.</summary>
    public Guid CheckoutId { get; private set; }
    /// <summary>شناسه سبد در همان دامنه مالک.</summary>
    public Guid CartId { get; private set; }
    /// <summary>نسخه دقیق سبد.</summary>
    public int CartVersion { get; private set; }
    /// <summary>نسخه قرارداد شکل intent.</summary>
    public int IntentSchemaVersion { get; private set; }
    /// <summary>شناسه اقتصادی مشتری تأییدشده.</summary>
    public Guid CustomerId { get; private set; }
    /// <summary>شناسه کاربر احرازشده مالک.</summary>
    public Guid ActorUserId { get; private set; }
    /// <summary>شناسه فروشگاه مالک.</summary>
    public Guid StoreId { get; private set; }
    /// <summary>هویت پایدار دامنه تجاری مالک.</summary>
    public string CommerceScope { get; private set; } = string.Empty;
    /// <summary>اثر انگشت طرح پذیرفته‌شده.</summary>
    public string AcceptedPlanFingerprint { get; private set; } = string.Empty;
    /// <summary>نسخه سیاست مصوب طرح.</summary>
    public long PolicyVersion { get; private set; }
    /// <summary>ماده منجمد انتخاب‌های پذیرفته‌شده.</summary>
    public string AcceptedSelectionsJson { get; private set; } = string.Empty;
    /// <summary>وضعیت پایدار چرخه intent.</summary>
    public string Status { get; private set; } = "Accepted";
    /// <summary>رسید قطعی رزرو با هویت ثابت عملیات.</summary>
    public string? PromotionReserveReceiptJson { get; private set; }
    /// <summary>رسید قطعی آزادسازی همان تعهد.</summary>
    public string? PromotionReleaseReceiptJson { get; private set; }
    /// <summary>کد پایدار آخرین رد یا علت جبران.</summary>
    public string? LastFailureCode { get; private set; }
    /// <summary>زمان ثبت پذیرش معتبر.</summary>
    public DateTimeOffset AcceptedAt { get; private set; }
    /// <summary>زمان آخرین گذار پایدار.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }
    /// <summary>Durable Order-owned veto against future checkout creation, never cleared.</summary>
    public DateTimeOffset? PromotionExpiryBarrierAt { get; private set; }
    /// <summary>زمان ثبت مانع چرخه checkout.</summary>
    public DateTimeOffset? PromotionLifecycleFencedAt { get; private set; }
    /// <summary>زمان ایجاد معتبر checkout.</summary>
    public DateTimeOffset? PromotionCheckoutCreatedAt { get; private set; }
    // Separate immutable post-creation terminal event and receipt. Status retains the original reserve outcome.
    /// <summary>شناسه ثابت عملیات نهایی پس از ایجاد checkout.</summary>
    public Guid? PromotionPostCheckoutOperationId { get; private set; }
    /// <summary>شناسه رخداد مالک برای تصمیم نهایی.</summary>
    public Guid? PromotionPostCheckoutEventId { get; private set; }
    /// <summary>شناسه سفارش مرتبط با تصمیم نهایی.</summary>
    public Guid? PromotionPostCheckoutOrderId { get; private set; }
    /// <summary>زمان ثبت تصمیم نهایی مالک.</summary>
    public DateTimeOffset? PromotionPostCheckoutAt { get; private set; }
    /// <summary>ماده ثابت تصمیم نهایی مالک.</summary>
    public string? PromotionPostCheckoutDecisionJson { get; private set; }
    /// <summary>رسید قطعی عملیات نهایی پروموشن.</summary>
    public string? PromotionPostCheckoutReceiptJson { get; private set; }

    /// <summary>شناسه رخداد واقعی جبران مالک.</summary>
    public Guid? PromotionPostCheckoutCompensationEventId { get; private set; }
    /// <summary>زمان ثبت جبران واقعی مالک.</summary>
    public DateTimeOffset? PromotionPostCheckoutCompensatedAt { get; private set; }
    /// <summary>مرجع تغییرناپذیر مدرک جبران.</summary>
    public string? PromotionPostCheckoutCompensationReference { get; private set; }

    /// <summary>شناسه ثابت عملیات لغو پیش از checkout.</summary>
    public Guid? PromotionCancelOperationId { get; private set; }
    /// <summary>شناسه رخداد لغو مالک.</summary>
    public Guid? PromotionCancelEventId { get; private set; }
    /// <summary>زمان ثبت لغو معتبر مالک.</summary>
    public DateTimeOffset? PromotionCancelledAt { get; private set; }

    /// <summary>ماده اولیه intent را با هویت و شکل معتبر ایجاد می‌کند.</summary>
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

    /// <summary>همان intent را پیش از فراخوان مستقل رزرو در وضعیت pending قرار می‌دهد.</summary>
    public void MarkReservePending(DateTimeOffset now)
    {
        RequireStatus("Accepted");
        RequireMonotonicTime(now);
        Status = "ReservePending";
        UpdatedAt = now;
    }

    /// <summary>رسید قطعی رزرو را بعد از گذار مجاز ثبت می‌کند.</summary>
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

    /// <summary>تعهد جبران را بدون آزادسازی حدسی ثبت می‌کند.</summary>
    public void MarkCompensationPending(string failureCode, DateTimeOffset now)
    {
        if (Status is not ("Reserved" or "CompensationPending") || PromotionReserveReceiptJson is null)
            throw new ContractOperationException("order.promotion_intent.transition.invalid");
        RequireMonotonicTime(now);
        LastFailureCode = string.IsNullOrWhiteSpace(failureCode) ? "order.checkout.failed" : failureCode.Trim();
        Status = "CompensationPending";
        UpdatedAt = now;
    }

    /// <summary>رسید قطعی آزادسازی تعهد را ثبت می‌کند.</summary>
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
