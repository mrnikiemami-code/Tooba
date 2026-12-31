namespace Tooba.Promotion.Contracts.Checkout.V2;

/// <summary>Expected exact prepared plan identity, not an authorization grant. All facts must
/// be verified independently by Promotion and the relevant owners.</summary>
public sealed record PromotionAcceptedReserveIdentity(string DeploymentId, string Edition, string? TenantId,
    Guid StoreId, string Market, string PolicyFingerprint, string PlanId, long Generation, string Currency,
    int CurrencyScale, DateTimeOffset AcceptedFrom, DateTimeOffset AcceptedUntil, string AcceptanceReference)
{
    /// <inheritdoc />
    public override string ToString() => nameof(PromotionAcceptedReserveIdentity);
}

/// <summary>هویت دقیق کاربر و مشتری از مسیر معتبر پذیرش.</summary>
public sealed record PromotionVerifiedAcceptedSubject(Guid ActorUserId, Guid CustomerId);

/// <summary>Only an authentic finalized receipt can represent a known outcome. An error without
/// a receipt is not a durable rejection and must retain the Order operation for recovery.</summary>
public sealed record PromotionAcceptedReserveAttempt(PromotionClaimReceipt? Receipt, string? ErrorCode)
{
    /// <inheritdoc />
    public override string ToString() => nameof(PromotionAcceptedReserveAttempt);
}

/// <summary>In-process Order to Promotion handoff, independent of the terminal claim commands.
/// No public API, no guest/coupon/composition activation.</summary>
public interface IPromotionAcceptedReserveV2
{
    /// <summary>پذیرش واقعی و هویت مشتری را بدون رزرو احراز می‌کند.</summary>
    Task<PromotionVerifiedAcceptedSubject?> VerifyAcceptedAsync(ReservePromotionClaimRequest request,
        PromotionAcceptedReserveIdentity expected, CancellationToken token);
    /// <summary>رزرو مستقل را پس از کنترل مجدد intent اجرا می‌کند.</summary>
    Task<PromotionAcceptedReserveAttempt> ReserveAcceptedAsync(ReservePromotionClaimRequest request,
        PromotionAcceptedReserveIdentity expected, Guid expectedCustomerId, CancellationToken token);
}
