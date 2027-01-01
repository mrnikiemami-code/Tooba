using System.Data.Common;

namespace Tooba.Cart.Contracts.Checkout;

/// <summary>Original H0 cart line, not a new quote or authorization. Quantity and quoted
/// amount are exact native decimals; all original lines must match, including reservation IDs.</summary>
public sealed record PromotionCheckoutCartLine(Guid CartLineId, Guid OfferId, Guid VariantId,
    Guid SellerPartyId, Guid PriceId, Guid? MerchandisingCampaignId, Guid? ExistingReservationId,
    decimal Quantity, decimal QuotedUnitAmount, DateTimeOffset QuotedAt);

/// <summary>Exact original H0 operation/checkout/cart and authenticated owner facts. No
/// storefront DTO, guest secret, or caller authority. Cart independently verifies actor,
/// commerce scope, original version, expiry and every original line under its own row locks.</summary>
public sealed record PromotionCheckoutCartRequest(Guid OperationId, Guid CheckoutId, Guid CartId,
    int OriginalVersion, Guid ActorUserId, Guid StoreId, string Market, string Channel, string Currency,
    DateTimeOffset CartExpiresAt, string OriginalCaptureFingerprint,
    IReadOnlyList<PromotionCheckoutCartLine> Lines);

/// <summary>The original durable conversion identity. A staged result is NOT a committed effect;
/// only a separate owner-primary read after the Order transaction commits establishes that.</summary>
public sealed record PromotionCheckoutCartReceipt(Guid OperationId, Guid CheckoutId, Guid CartId,
    int OriginalVersion, int ConvertedVersion, Guid ActorUserId, Guid StoreId, string OriginalCaptureFingerprint,
    string RequestFingerprint, DateTimeOffset ConvertedAt);

/// <summary>Opaque Cart-owned lock/session within the caller's exact co-located local transaction.
/// Disposal never commits/rolls back that transaction. Original holds were matched to actual Cart
/// rows while locked. No transfer of ownership until the actual original conversion commits.</summary>
public interface IPromotionCheckoutCartFence : IAsyncDisposable
{
    /// <summary>Original cart line IDs to verified historical hold IDs; no guessed/reacquired IDs.</summary>
    IReadOnlyDictionary<Guid, Guid> OriginalCartHolds { get; }

    /// <summary>Stages only the exact original Cart conversion and its immutable receipt.
    /// A null requires abort of the caller's transaction. No price, Inventory release or commit.</summary>
    Task<PromotionCheckoutCartReceipt?> StageConversionAsync(CancellationToken token);
}

/// <summary>Internal technology seam for co-located Order/Cart writes, NOT an HTTP/gRPC port.
/// Both owners verify the SAME primary database and caller local physical transaction; no ambient
/// transactions or cross-database enlistment. The caller must hold its exact original Order
/// operation/finality fence and abort on any missing result. No access to Cart DbContext is exposed.</summary>
public interface IPromotionCheckoutCartTransactionPort
{
    /// <summary>Locks the exact active original Cart and all its bounded line rows, retaining
    /// the locks until the caller's Order transaction ends. Never converts an unrelated winner.</summary>
    Task<IPromotionCheckoutCartFence?> AcquireAsync(PromotionCheckoutCartRequest request,
        DbTransaction transaction, int maximumLines, CancellationToken token);

    /// <summary>Independent primary-only readback of the exact original committed effect.
    /// Null is unknown/not proved, never permission to create a replacement checkout.</summary>
    Task<PromotionCheckoutCartReceipt?> ReadCommittedAsync(PromotionCheckoutCartRequest request,
        int maximumLines, CancellationToken token);
}
