namespace Tooba.Inventory.Infrastructure.Persistence;

/// <summary>Inventory-owned immutable original effect. Scope and actor are binding evidence,
/// not standalone authentication. Only persisted alongside all actual holds in one transaction.</summary>
internal sealed class PromotionCheckoutStockReceiptRecord
{
    public Guid OperationId { get; init; }
    public Guid CheckoutId { get; init; }
    public Guid CartId { get; init; }
    public Guid ActorUserId { get; init; }
    public string ScopeFingerprint { get; init; } = null!;
    public string RequestFingerprint { get; init; } = null!;
    public string ReceiptFingerprint { get; init; } = null!;
    public int HoldCount { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
}

/// <summary>Unique reservation assignment across V2 checkouts, including original reused holds.</summary>
internal sealed class PromotionCheckoutStockHoldRecord
{
    public Guid ReservationId { get; init; }
    public Guid OperationId { get; init; }
    public Guid OrderLineId { get; init; }
    public Guid? ComponentId { get; init; }
    public Guid SellerPartyId { get; init; }
    public Guid OfferId { get; init; }
    public Guid VariantId { get; init; }
    public Guid UnitOfMeasureId { get; init; }
    public decimal Quantity { get; init; }
    public Guid StockItemId { get; init; }
    public bool Reused { get; init; }
}
