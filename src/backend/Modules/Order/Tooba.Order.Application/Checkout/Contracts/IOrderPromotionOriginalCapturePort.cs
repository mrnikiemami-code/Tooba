using Tooba.Order.Contracts.Storefront;

namespace Tooba.Order.Application.Checkout.Contracts;

/// <summary>Exact H0 lookup disposition. Only independently proven primary absence permits a fresh quote.</summary>
public enum OrderPromotionOriginalCaptureStatus
{
    Unavailable = 0,
    Absent = 1,
    Found = 2,
    Conflict = 3
}

/// <summary>Private Order owner receipt. Never a public storefront response, signature, or execution grant.</summary>
public sealed record OrderPromotionOriginalCaptureReceipt(OrderPromotionCheckoutAcceptanceBinding Binding,
    StorefrontPromotionAcceptanceQuoteCapture Capture, DateTimeOffset CapturedAt, string Fingerprint)
{
    /// <inheritdoc />
    public override string ToString() => nameof(OrderPromotionOriginalCaptureReceipt);
}

/// <summary>Found requires the original independently stored receipt; every other outcome has no material.</summary>
public sealed record OrderPromotionOriginalCaptureResult(OrderPromotionOriginalCaptureStatus Status,
    OrderPromotionOriginalCaptureReceipt? Original = null);

/// <summary>Explicit Order-owned H0 read and durable capture command. Never called by read-only readiness.
/// Only the authenticated acceptance handoff may invoke the command using the same-pass owner capture;
/// no reprice, reserve, payment or external write is implemented here.</summary>
public interface IOrderPromotionOriginalCapturePort
{
    /// <summary>Reads exact original or independently proven primary absence; unavailable must not reprice.</summary>
    Task<OrderPromotionOriginalCaptureResult> ReadOriginalAsync(OrderPromotionReserveLookup key, Guid actor,
        CancellationToken token);

    /// <summary>Stores exact original H0 before any positive reserve or negative checkout materialization.</summary>
    Task<OrderPromotionOriginalCaptureResult> CaptureOriginalAsync(OrderPromotionCheckoutAcceptanceBinding binding,
        StorefrontPromotionAcceptanceQuoteCapture capture, CancellationToken token);
}
