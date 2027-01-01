using System.Numerics;

namespace Tooba.Promotion.Infrastructure.Persistence;

// Owned relational rows only. Mutations are performed by the publication/claim transaction, never by request binding.
internal sealed class PromotionClaimRow
{
    public Guid ClaimId { get; set; }
    public required string ScopeFingerprint { get; set; }
    public Guid? ActorUserId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? GuestBinding { get; set; }
    public Guid CartId { get; set; }
    public int CartVersion { get; set; }
    public Guid CheckoutId { get; set; }
    public Guid OrderIntentId { get; set; }
    public required string PlanId { get; set; }
    public required string AcceptedFingerprint { get; set; }
    public long PolicyVersion { get; set; }
    public required string PolicyFingerprint { get; set; }
    public long Generation { get; set; }
    public required string Currency { get; set; }
    public int CurrencyScale { get; set; }
    public required string Status { get; set; }
    public long Version { get; set; }
    public DateTimeOffset AcceptedFrom { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public Guid? ConsumedOrderId { get; set; }
    public DateTimeOffset? TerminalAt { get; set; }
    public string? TerminalReason { get; set; }
}

internal sealed class PromotionClaimCampaignRow
{
    public Guid ClaimId { get; set; }
    public Guid CampaignId { get; set; }
    public Guid RevisionId { get; set; }
    public long CommercialRevision { get; set; }
    public long PublicationVersion { get; set; }
    public long Epoch { get; set; }
    public required string TermsFingerprint { get; set; }
    public required string PayloadHash { get; set; }
    public long PolicyVersion { get; set; }
    public required string PolicyFingerprint { get; set; }
    public required string EvidenceHash { get; set; }
    public DateTimeOffset WindowFrom { get; set; }
    public DateTimeOffset? WindowUntil { get; set; }
    public Guid? OrderId { get; set; }
}

internal sealed class PromotionClaimAllocationRow
{
    public Guid ClaimId { get; set; }
    public Guid CampaignId { get; set; }
    public int Ordinal { get; set; }
    public required string RowKind { get; set; }
    public int? ParentOrdinal { get; set; }
    public Guid BenefitId { get; set; }
    public Guid? ComponentId { get; set; }
    public Guid? LineId { get; set; }
    public Guid? ShipmentGroupId { get; set; }
    public Guid? CommitmentId { get; set; }
    public int Dimension { get; set; }
    public long? AmountMinor { get; set; }
    public long? QuantityScaled { get; set; }
    public int? QuantityScale { get; set; }
    public long? OriginalMinor { get; set; }
    public long? RemainingMinor { get; set; }
    public string? FunderRole { get; set; }
    public Guid? ProviderId { get; set; }
    public Guid? FundingAllocationId { get; set; }
    public long? ResidualMinor { get; set; }
    public int SnapshotVersion { get; set; }
    public required string Snapshot { get; set; }
    public required string SnapshotHash { get; set; }
}

internal sealed class PromotionCapacityRow
{
    public Guid CampaignId { get; set; }
    public required string BucketKey { get; set; }
    public int Kind { get; set; }
    public int Scale { get; set; }
    public string? Currency { get; set; }
    public string? FunderRole { get; set; }
    public Guid? ProviderId { get; set; }
    public Guid? CustomerId { get; set; }
    public string? Period { get; set; }
    public DateTimeOffset? WindowStart { get; set; }
    public DateTimeOffset? WindowEnd { get; set; }
    public long DefinitionVersion { get; set; }
    public required string LimitMode { get; set; }
    public long? EffectiveLimitUnits { get; set; }
    public BigInteger Reserved { get; set; }
    public BigInteger Consumed { get; set; }
    public long Version { get; set; }
}

internal sealed class PromotionClaimDemandRow
{
    public Guid ClaimId { get; set; }
    public Guid CampaignId { get; set; }
    public required string BucketKey { get; set; }
    public int Scale { get; set; }
    public long Units { get; set; }
    public long DefinitionVersion { get; set; }
}

internal sealed class PromotionCapacityMovementRow
{
    public Guid ClaimId { get; set; }
    public Guid CampaignId { get; set; }
    public required string BucketKey { get; set; }
    public long TransitionVersion { get; set; }
    public Guid OperationId { get; set; }
    public required string Kind { get; set; }
    public long ReservedDelta { get; set; }
    public long ConsumedDelta { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string? Reason { get; set; }
}

internal sealed class PromotionOperationReceiptRow
{
    public required string TrustedNamespace { get; set; }
    public required string PrincipalScope { get; set; }
    public Guid OperationId { get; set; }
    public required string Kind { get; set; }
    public required string IntentHash { get; set; }
    public Guid? ClaimId { get; set; }
    public required string ResultCode { get; set; }
    public long? ResultVersion { get; set; }
    public int ReceiptSchema { get; set; }
    public required string ResultPayload { get; set; }
    public DateTimeOffset CommittedAt { get; set; }
}

// Durable scope-specific deny latch; no automatic or direct reset.
internal sealed class PromotionReconciliationStopRow
{
    public required string ScopeFingerprint { get; set; }
    public DateTimeOffset ObservedAt { get; set; }
    public DateTimeOffset StoppedAt { get; set; }
    public int FaultMask { get; set; }
    public int FindingCount { get; set; }
}

internal sealed class PromotionClaimAllocationManifestRow
{
    public Guid ClaimId { get; set; }
    public Guid CampaignId { get; set; }
    public string TrustedNamespace { get; set; } = "";
    public string PrincipalScope { get; set; } = "";
    public Guid ReserveOperationId { get; set; }
    public Guid ReservedEventId { get; set; }
    public int SchemaVersion { get; set; }
    public int RowCount { get; set; }
    public string Fingerprint { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
