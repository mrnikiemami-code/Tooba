namespace Tooba.Promotion.Infrastructure.Persistence;

// Internal relational rows only; not request/response models. Scope is the canonical M1
// fingerprint. The immutable token row owns publication/policy identity for bindings.
// No raw code, HMAC key, cookie or guest secret is persisted.
internal sealed class PromotionCouponRotationRow
{
    public required string ScopeFingerprint { get; set; }
    public long Generation { get; set; }
    public int CurrentKeyVersion { get; set; }
    public int? PreviousKeyVersion { get; set; }
    public DateTimeOffset? PreviousUntil { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public override string ToString() => "[protected coupon persistence row]";
}

internal sealed class PromotionCouponTokenRow
{
    public Guid TokenId { get; set; }
    public required string ScopeFingerprint { get; set; }
    public Guid CampaignId { get; set; }
    public Guid RevisionId { get; set; }
    public long CommercialRevision { get; set; }
    public long PolicyVersion { get; set; }
    public required string PolicyFingerprint { get; set; }
    public int Access { get; set; }
    public Guid? ActorUserId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? GuestBinding { get; set; }
    public int Quota { get; set; }
    public long? UseLimit { get; set; }
    public int Reuse { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset ValidFrom { get; set; }
    public DateTimeOffset ValidUntil { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public long Reserved { get; set; }
    public long Spent { get; set; }
    public long Version { get; set; }
    public override string ToString() => "[protected coupon persistence row]";
}

internal sealed class PromotionCouponLookupRow
{
    public int KeyVersion { get; set; }
    public required byte[] Digest { get; set; }
    public Guid TokenId { get; set; }
    public long RotationGeneration { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public override string ToString() => "[protected coupon persistence row]";
}

internal sealed class PromotionCouponBindingRow
{
    public Guid ReferenceId { get; set; }
    public Guid TokenId { get; set; }
    public Guid? ActorUserId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? GuestBinding { get; set; }
    public Guid CartId { get; set; }
    public int CartVersion { get; set; }
    public DateTimeOffset ValidFrom { get; set; }
    public DateTimeOffset ValidUntil { get; set; }
    public override string ToString() => "[protected coupon persistence row]";
}

internal sealed class PromotionCouponRedemptionRow
{
    public Guid ClaimId { get; set; }
    public Guid CampaignId { get; set; }
    public Guid TokenId { get; set; }
    public Guid ReferenceId { get; set; }
    public int FrozenReuse { get; set; }
    public required string Status { get; set; }
    public long ClaimVersion { get; set; }
    public Guid ReserveOperationId { get; set; }
    public DateTimeOffset ReservedAt { get; set; }
    public Guid? TerminalOperationId { get; set; }
    public DateTimeOffset? TerminalAt { get; set; }
    public bool SpentUse { get; set; }
    public override string ToString() => "[protected coupon persistence row]";
}

internal sealed class PromotionCouponMovementRow
{
    public Guid ClaimId { get; set; }
    public long TransitionVersion { get; set; }
    public Guid TokenId { get; set; }
    public long TokenVersion { get; set; }
    public Guid OperationId { get; set; }
    public required string Kind { get; set; }
    public long ReservedDelta { get; set; }
    public long SpentDelta { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public override string ToString() => "[protected coupon persistence row]";
}
