using Tooba.BuildingBlocks;

namespace Tooba.Inventory.Contracts.Checkout;

/// <summary>Exact preallocated order identity. The reference Offer of an all-of bundle is
/// not a stock obligation. Components are the actual native-quantity physical obligations.
/// Amounts here are stock quantities only, never prices, costs or refund values.</summary>
public sealed record PromotionCheckoutStockLine(
    Guid OrderLineId, Guid? CartLineId, Guid? GiftRowId, Guid SellerPartyId,
    Guid ReferenceOfferId, decimal Quantity,
    Guid? BundleId, long? BundleRevision, string? CompositionFingerprint,
    IReadOnlyList<PromotionCheckoutStockComponent> Components);

/// <summary>ComponentId is null for a direct paid/gift line, otherwise the exact original
/// component identity (not the parent bundle). Quantity is the TOTAL native quantity for this line.
/// A reusable hold may be supplied only for the original direct paid Cart line.</summary>
public sealed record PromotionCheckoutStockComponent(Guid? ComponentId, Guid OfferId,
    Guid VariantId, Guid UnitOfMeasureId, int QuantityScale, decimal? QuantityStep,
    QuantityRoundingMode RoundingMode, decimal Quantity, Guid? ExistingReservationId);

/// <summary>Original H0/H1 identity and complete physical vector. These are binding facts,
/// not caller authorization. The owner command must independently verify the original authorized
/// Order operation and Cart fence before admitting any mutation. H1 is absent only for
/// independently proved NoEligible checkout. The owner controls the approved size and TTL.</summary>
public sealed record PromotionCheckoutStockRequest(Guid OperationId, Guid CheckoutId, Guid CartId,
    int CartVersion, Guid ActorUserId, string ScopeFingerprint, string OriginalCaptureFingerprint,
    string? ClaimAllocationFingerprint, DateTimeOffset ExpiresAt,
    IReadOnlyList<PromotionCheckoutStockLine> Lines);

/// <summary>One actual owner reservation, never a provisional assignment or parent bundle hold.
/// Reused distinguishes the original exact Cart hold from stock acquired for this operation.</summary>
public sealed record PromotionCheckoutStockHold(Guid OrderLineId, Guid? ComponentId,
    Guid SellerPartyId, Guid OfferId, Guid VariantId, Guid UnitOfMeasureId, decimal Quantity,
    Guid StockItemId, Guid ReservationId, bool Reused);

/// <summary>Immutable original vector effect, not proof that all holds remain live today.</summary>
public sealed record PromotionCheckoutStockReceipt(Guid OperationId, Guid CheckoutId, Guid CartId,
    string RequestFingerprint, DateTimeOffset RecordedAt,
    IReadOnlyList<PromotionCheckoutStockHold> Holds);

/// <summary>Unknown must retain original operation; no new identity or best-effort release
/// without independently established original effect. Historical receipt is distinct from Live.</summary>
public enum PromotionCheckoutStockOutcome
{
    /// <summary>No verified result (including lost response or corrupt read).</summary>
    Unknown = 0,
    /// <summary>Exact original committed receipt; all holds were independently verified live.</summary>
    Live = 1,
    /// <summary>Exact original committed receipt exists but is not fully live.</summary>
    Historical = 2,
    /// <summary>Owner proved no effect for this exact operation.</summary>
    NoEffect = 3,
    /// <summary>Same original identity bound to other material or hold ownership.</summary>
    Conflict = 4,
}

/// <summary>Owner result separates original receipt from operational liveness.</summary>
public sealed record PromotionCheckoutStockResult(PromotionCheckoutStockOutcome Outcome,
    PromotionCheckoutStockReceipt? Receipt);
