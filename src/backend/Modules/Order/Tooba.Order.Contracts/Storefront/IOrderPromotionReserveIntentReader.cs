using System.Text.Json.Serialization;

namespace Tooba.Order.Contracts.Storefront;

/// <summary>Exact owner namespace, not a client-supplied authority.</summary>
public sealed record OrderPromotionIntentScope(string DeploymentId, string Edition, string? TenantId, Guid StoreId, string Market);

/// <summary>انتخاب شناسه‌دار روش پرداخت در ارز مشخص.</summary>
public sealed record OrderPromotionPaymentChoice(string Currency, Guid MethodId);

/// <summary>انتخاب دقیق هدیه روی نسخه و تعهد معتبر.</summary>
public sealed record OrderPromotionGiftChoice(Guid CampaignId, Guid RevisionId, string TermsFingerprint,
    Guid BenefitId, Guid RowId, Guid EffectiveCommitmentId, string? CompositionFingerprint = null);

/// <summary>Frozen singleton selections. V2 may contain only the opaque protected coupon reference, never code or key.</summary>
public sealed record OrderPromotionIntentSelections(OrderPromotionPaymentChoice? Payment,
    long? ShippingSelectionRevision, IReadOnlyList<OrderPromotionGiftChoice> Gifts,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ProtectedCouponReference = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(OrderPromotionIntentSelections);
}

/// <summary>Versioned material stored only after verifying the actual server-prepared plan.
/// A material instance is not a capability; the Order reader must verify its durable record.</summary>
public sealed record OrderPromotionAcceptedMaterial(int Version, OrderPromotionIntentScope Scope,
    string PolicyFingerprint, string PlanId, long Generation, string Currency, int CurrencyScale,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil,
    string AcceptanceReference, OrderPromotionIntentSelections Selections)
{
    /// <inheritdoc />
    public override string ToString() => nameof(OrderPromotionAcceptedMaterial);
}

/// <summary>هویت کامل عملیات و intent برای خواندن مالک.</summary>
public sealed record OrderPromotionReserveLookup(Guid OperationId, Guid IntentId, Guid ClaimId,
    Guid CheckoutId, Guid CartId);

/// <summary>Verified immutable intent material read from the Order primary for the current authenticated actor.
/// ReplayOnly never permits a new reserve; it allows only exact operation receipt recovery.</summary>
public sealed record OrderPromotionReserveAuthority(Guid OperationId, Guid IntentId, Guid ClaimId,
    Guid CheckoutId, Guid CartId, int CartVersion, int IntentSchemaVersion, Guid CustomerId,
    Guid ActorUserId, string AcceptedPlanFingerprint, long PolicyVersion,
    OrderPromotionAcceptedMaterial Material, bool ReplayOnly)
{
    /// <inheritdoc />
    public override string ToString() => nameof(OrderPromotionReserveAuthority);
}

/// <summary>Order-owned, authenticated in-process read seam. No API endpoint or grant from request DTOs.</summary>
public interface IOrderPromotionReserveIntentReader
{
    /// <summary>مدرک معتبر مالک را برای هویت دقیق درخواست می‌خواند.</summary>
    Task<OrderPromotionReserveAuthority?> ReadAsync(OrderPromotionReserveLookup key, CancellationToken cancellationToken);
}
