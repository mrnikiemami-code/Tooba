#pragma warning disable CS1591
namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Server-owned SetPrice offer selection set referenced by a canonical benefit (never embedded IDs).
/// </summary>
public sealed class BenefitOfferSelectionSet
{
    public Guid SelectionSetId { get; set; }
    public Guid? OwnerSellerId { get; set; }
    public string Currency { get; set; } = string.Empty;
    public long SpecialPriceMinor { get; set; }
    public string Market { get; set; } = string.Empty;
    public int MemberCount { get; set; }
    public long Revision { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Committed membership row of one benefit offer selection set.</summary>
public sealed class BenefitOfferSelectionMember
{
    public Guid SelectionSetId { get; set; }
    public Guid OfferId { get; set; }
}

/// <summary>Durable, cancellable edit session over a selection set (or over a not-yet-created set).</summary>
public sealed class BenefitOfferSelectionSession
{
    public Guid SessionId { get; set; }
    public Guid RequestId { get; set; }
    public Guid? SelectionSetId { get; set; }
    public Guid? OwnerSellerId { get; set; }
    public string Currency { get; set; } = string.Empty;
    public long SpecialPriceMinor { get; set; }
    public string Market { get; set; } = string.Empty;
    public long BaseSetRevision { get; set; }
    public long Revision { get; set; }
    public int MemberCount { get; set; }
    public string State { get; set; } = "editing";
    public bool ClearedBase { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public long? CommittedSetRevision { get; set; }
}

/// <summary>Sparse staged override: true adds a member, false removes a base member.</summary>
public sealed class BenefitOfferSelectionSessionMember
{
    public Guid SessionId { get; set; }
    public Guid OfferId { get; set; }
    public bool IsSelected { get; set; }
}

/// <summary>Idempotency receipt for one staged mutation (delta/select-all/clear/remove-invalid).</summary>
public sealed class BenefitOfferSelectionOperation
{
    public Guid OperationId { get; set; }
    public string ScopeKey { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Fingerprint { get; set; } = string.Empty;
    public long ResultRevision { get; set; }
    public int ResultMemberCount { get; set; }
    public int Added { get; set; }
    public int Removed { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
