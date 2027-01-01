namespace Tooba.Cart.Infrastructure.Persistence;

/// <summary>Immutable Cart-owned original conversion effect, written beside actual Converted
/// root in the caller's same local Order/Cart transaction.</summary>
internal sealed class PromotionCheckoutCartConversionRecord
{
    public Guid OperationId { get; init; }
    public Guid CheckoutId { get; init; }
    public Guid CartId { get; init; }
    public Guid ActorUserId { get; init; }
    public Guid StoreId { get; init; }
    public int OriginalVersion { get; init; }
    public int ConvertedVersion { get; init; }
    public string OriginalCaptureFingerprint { get; init; } = null!;
    public string RequestFingerprint { get; init; } = null!;
    public DateTimeOffset ConvertedAt { get; init; }
}
