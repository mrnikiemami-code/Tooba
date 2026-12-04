namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Owner-local, bounded selection-set and edit-overlay persistence boundary.</summary>
public interface IPromotionConditionMembershipStore
{
    Task<PromotionMembershipTarget> InspectAsync(PromotionMembershipScope scope, Guid versionId, Guid selectionSetId, CancellationToken token);
    Task<PromotionMembershipPage> ReadPageAsync(PromotionMembershipScope scope, Guid versionId, Guid selectionSetId,
        Guid? afterReferenceId, int pageSize, CancellationToken token);
    Task<PromotionMembershipPage> ProbeAsync(PromotionMembershipScope scope, Guid versionId, Guid selectionSetId,
        IReadOnlyCollection<Guid> ids, CancellationToken token);

    Task<PromotionSelectionEditSessionSnapshot> BeginEditAsync(PromotionMembershipScope scope, Guid versionId,
        Guid selectionSetId, long expectedVersionRevision, long expectedSetRevision, CancellationToken token);
    Task<PromotionSelectionEditSessionSnapshot> GetEditSessionAsync(PromotionMembershipScope scope, Guid sessionId, CancellationToken token);
    Task<PromotionSelectionEditPage> ReadEditPageAsync(PromotionMembershipScope scope, Guid sessionId,
        Guid? afterReferenceId, int pageSize, CancellationToken token);
    Task<IReadOnlyList<Guid>> ProbeEditAsync(PromotionMembershipScope scope, Guid sessionId,
        IReadOnlyCollection<Guid> ids, CancellationToken token);
    Task<PromotionSelectionEditSessionSnapshot> ApplyEditDeltaAsync(PromotionMembershipScope scope, Guid sessionId,
        long expectedSessionRevision, string locale, IReadOnlyCollection<Guid> add, IReadOnlyCollection<Guid> remove,
        CancellationToken token);
    Task<PromotionMembershipReceipt> ConfirmEditAsync(PromotionMembershipScope scope, Guid sessionId,
        long expectedSessionRevision, CancellationToken token);
    Task<PromotionSelectionEditSessionSnapshot> CancelEditAsync(PromotionMembershipScope scope, Guid sessionId,
        long expectedSessionRevision, CancellationToken token);
    Task<int> CleanupExpiredAsync(DateTimeOffset now, int batchSize, CancellationToken token);
}

/// <summary>Server-authoritative selection-set metadata; no membership IDs are included.</summary>
public sealed record PromotionMembershipTarget(Guid SelectionSetId, string ReferenceKind, int TotalCount,
    long VersionRevision, long SetRevision, int MaximumMembers, Guid? OwnerSellerId);

/// <summary>One keyset page. NextCursor is the last returned identity when another page exists.</summary>
public sealed record PromotionMembershipPage(IReadOnlyList<Guid> ReferenceIds, int TotalCount, long Revision, Guid? NextCursor);

/// <summary>One durable edit-session handle; no selected IDs are returned.</summary>
public sealed record PromotionSelectionEditSessionSnapshot(Guid SessionId, Guid SelectionSetId,
    long BaseVersionRevision, long BaseSetRevision, long Revision, int MemberCount, string State,
    DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? ClosedAt);

/// <summary>One keyset page from the effective (base plus staged override) membership view.</summary>
public sealed record PromotionSelectionEditPage(IReadOnlyList<Guid> ReferenceIds, int TotalCount,
    long SessionRevision, Guid? NextCursor);

/// <summary>Receipt for the committed set change, not the raw requested delta.</summary>
public sealed record PromotionMembershipReceipt(int Added, int Removed, int TotalCount,
    long VersionRevision, long SetRevision);

/// <summary>Authenticated Promotion scope; null seller is permitted only for an already-authorized admin caller.</summary>
public sealed record PromotionMembershipScope(Guid PromotionId, Guid? SellerPartyId);
