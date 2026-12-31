namespace Tooba.Order.Infrastructure.Persistence;

/// <summary>Order-primary original H0 acceptance material. Technical persistence row, not a claim,
/// checkout, or payment. Payload remains private to Order and is never logged; exact UTF-8 text
/// and captured UTC ticks preserve the original codec fingerprint without JSONB/time precision loss.</summary>
internal sealed class OrderPromotionCheckoutCaptureRow
{
    private OrderPromotionCheckoutCaptureRow() { }

    public Guid OperationId { get; private set; }
    public Guid IntentId { get; private set; }
    public Guid ClaimId { get; private set; }
    public Guid CheckoutId { get; private set; }
    public Guid CartId { get; private set; }
    public Guid ActorUserId { get; private set; }
    public Guid StoreId { get; private set; }
    public int CartVersion { get; private set; }
    public int SchemaVersion { get; private set; }
    public string AcceptanceReference { get; private set; } = string.Empty;
    public string PayableFingerprint { get; private set; } = string.Empty;
    public string PayloadFingerprint { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public long CapturedAtUtcTicks { get; private set; }

    public override string ToString() => nameof(OrderPromotionCheckoutCaptureRow);
}
