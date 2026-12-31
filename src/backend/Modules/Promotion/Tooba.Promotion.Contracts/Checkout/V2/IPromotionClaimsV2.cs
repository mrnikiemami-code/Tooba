using System.Text.Json.Serialization;
using Tooba.BuildingBlocks.Results;

namespace Tooba.Promotion.Contracts.Checkout.V2;

/// <summary>Identity of one displayed gift choice, subject to complete server re-evaluation.</summary>
public sealed record CheckoutGiftSelection(Guid CampaignId, Guid RevisionId, string TermsFingerprint,
    Guid BenefitId, Guid RowId, Guid EffectiveCommitmentId, string? CompositionFingerprint = null);

/// <summary>Id-only selections accepted for a new claim evaluation. Shipping is the persisted Order revision.</summary>
public sealed record PromotionClaimSelections(CheckoutPaymentSelection? Payment,
    long? ShippingSelectionRevision, IReadOnlyList<CheckoutGiftSelection> Gifts,
    Guid? ProtectedCouponReference = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(PromotionClaimSelections);
}

/// <summary>Accepted intent identity. No client-supplied economics or service capability.</summary>
public sealed record ReservePromotionClaimRequest(Guid OperationId, Guid ClaimId, Guid CheckoutId,
    Guid OrderIntentId, Guid CartId, int CartVersion, int IntentSchemaVersion,
    string AcceptedPlanFingerprint, long PolicyVersion, PromotionClaimSelections Selections,
    [property: JsonIgnore] string? GuestSecret = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(ReservePromotionClaimRequest);
}

/// <summary>Commit only after a verified final Order event bound to the same claim.</summary>
public sealed record CommitPromotionClaimRequest(Guid OperationId, Guid ClaimId, Guid CheckoutId,
    long ExpectedClaimVersion, Guid OrderIntentId, Guid OrderId, Guid FinalOrderEventId);

/// <summary>Request to release based on an Order-owned cancellation or compensation event.</summary>
public enum PromotionClaimReleaseReason
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>لغو Checkout با رخداد معتبر مالک.</summary>
    CheckoutCancelled,
    /// <summary>رد قطعی سفارش از سوی مالک.</summary>
    OrderRejected,
    /// <summary>جبران مبتنی بر مدرک معتبر مالک.</summary>
    Compensation
}

/// <summary>Release with an authorized Order event; never infers expiry or a financial refund.</summary>
public sealed record ReleasePromotionClaimRequest(Guid OperationId, Guid ClaimId, Guid CheckoutId,
    long ExpectedClaimVersion, Guid OrderIntentId, Guid? OrderId, Guid OrderEventId, PromotionClaimReleaseReason Reason);

/// <summary>Read/recover precisely one known identifier in the owner checkout scope.</summary>
public sealed record GetPromotionClaimRequest(Guid CheckoutId, Guid CartId, Guid? ClaimId = null,
    Guid? OperationId = null, [property: JsonIgnore] string? GuestSecret = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(GetPromotionClaimRequest);
}

/// <summary>Only durable states. Unknown/default is never a successful command outcome.</summary>
public enum PromotionClaimStatus
{
    /// <summary>وضعیت معتبر احراز نشده است.</summary>
    Unknown = 0,
    /// <summary>تعهد رزرو شده و هنوز مصرف نشده است.</summary>
    Reserved,
    /// <summary>تعهد یک‌بار به مصرف قطعی تبدیل شده است.</summary>
    Consumed,
    /// <summary>تعهد آزاد شده است.</summary>
    Released,
    /// <summary>تعهد منقضی و آزاد شده است.</summary>
    Expired
}

/// <summary>Durable claim identity and state, without private actor or financial details.</summary>
public sealed record PromotionClaimSnapshot(Guid ClaimId, Guid CheckoutId, PromotionClaimStatus Status,
    long Version, DateTimeOffset ExpiresAt);

/// <summary>Durable operation receipt. A recorded rejection may have no claim or event yet.
/// Commands return failures for rejections; recovery may read the recorded stable rejection code.</summary>
public sealed record PromotionClaimReceipt(Guid OperationId, Guid ClaimId, PromotionClaimSnapshot? Claim,
    Guid? EventId, string? RejectionCode = null);

/// <summary>Claim state and, for lookup by operation, the receipt of that same operation.</summary>
public sealed record PromotionClaimReadResult(PromotionClaimSnapshot? Claim, PromotionClaimReceipt? Receipt);

/// <summary>Versioned in-process claim boundary. Owner proof and durable handlers are required; no public route or activation switch.</summary>
public interface IPromotionClaimsV2
{
    /// <summary>درخواست رزرو نسخه‌دار را به مالک تعهد ارسال می‌کند.</summary>
    Task<Result<PromotionClaimReceipt>> ReserveAsync(ReservePromotionClaimRequest request, CancellationToken token);
    /// <summary>رزرو معتبر را طبق فرمان مالک به مصرف قطعی تبدیل می‌کند.</summary>
    Task<Result<PromotionClaimReceipt>> CommitAsync(CommitPromotionClaimRequest request, CancellationToken token);
    /// <summary>رزرو معتبر را طبق فرمان مالک آزاد می‌کند.</summary>
    Task<Result<PromotionClaimReceipt>> ReleaseAsync(ReleasePromotionClaimRequest request, CancellationToken token);
    /// <summary>وضعیت تعهد و رسید عملیات منطبق را از مالک می‌خواند.</summary>
    Task<Result<PromotionClaimReadResult>> GetAsync(GetPromotionClaimRequest request, CancellationToken token);
}
