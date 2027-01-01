namespace Tooba.Order.Infrastructure.Persistence;

/// <summary>Original durable physical preparation BEFORE the first Inventory effect.</summary>
internal sealed class OrderPromotionStockPreparationRow
{
    public Guid OperationId { get; init; }
    public Guid CheckoutId { get; init; }
    public Guid CartId { get; init; }
    public Guid ActorUserId { get; init; }
    public Guid StoreId { get; init; }
    public string OriginalCaptureFingerprint { get; init; } = null!;
    public string PayloadFingerprint { get; init; } = null!;
    public string Payload { get; init; } = null!;
    public long PreparedAtUtcTicks { get; init; }
}
