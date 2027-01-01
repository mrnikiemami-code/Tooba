namespace Tooba.Order.Infrastructure.Persistence;

/// <summary>Immutable original H2 snapshot, written with the actual Checkout aggregate. No later
/// financial state, payment or PII is inferred by this technical record.</summary>
internal sealed class OrderHistoricalFinancialSnapshotRow
{
    private OrderHistoricalFinancialSnapshotRow() { }

    internal static OrderHistoricalFinancialSnapshotRow Create(Guid checkoutId, Guid operationId, Guid cartId,
        Guid actorUserId, Guid storeId, int schemaVersion, long acceptedPayableMinor, string originalCaptureFingerprint,
        string snapshotFingerprint, string payloadFingerprint, string payload, long acceptedAtUtcTicks,
        string taxEvidencePayload, string taxEvidencePayloadFingerprint, string taxOwnerEvidenceFingerprint) =>
        new()
        {
            CheckoutId = checkoutId, OperationId = operationId, CartId = cartId, ActorUserId = actorUserId,
            StoreId = storeId, SchemaVersion = schemaVersion, AcceptedPayableMinor = acceptedPayableMinor,
            OriginalCaptureFingerprint = originalCaptureFingerprint, SnapshotFingerprint = snapshotFingerprint,
            PayloadFingerprint = payloadFingerprint, Payload = payload, AcceptedAtUtcTicks = acceptedAtUtcTicks,
            TaxEvidencePayload = taxEvidencePayload, TaxEvidencePayloadFingerprint = taxEvidencePayloadFingerprint,
            TaxOwnerEvidenceFingerprint = taxOwnerEvidenceFingerprint
        };

    public Guid CheckoutId { get; private set; }
    public Guid OperationId { get; private set; }
    public Guid CartId { get; private set; }
    public Guid ActorUserId { get; private set; }
    public Guid StoreId { get; private set; }
    public int SchemaVersion { get; private set; }
    public long AcceptedPayableMinor { get; private set; }
    public string OriginalCaptureFingerprint { get; private set; } = string.Empty;
    public string SnapshotFingerprint { get; private set; } = string.Empty;
    public string PayloadFingerprint { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public long AcceptedAtUtcTicks { get; private set; }
    public string? TaxEvidencePayload { get; private set; }
    public string? TaxEvidencePayloadFingerprint { get; private set; }
    public string? TaxOwnerEvidenceFingerprint { get; private set; }
    public override string ToString() => nameof(OrderHistoricalFinancialSnapshotRow);
}
