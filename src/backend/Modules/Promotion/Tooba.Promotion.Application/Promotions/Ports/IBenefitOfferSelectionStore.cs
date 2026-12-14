#pragma warning disable CS1591
namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Authenticated benefit offer-selection scope; null seller is the platform admin scope.</summary>
public sealed record BenefitOfferSelectionScope(Guid? SellerPartyId);

/// <summary>Durable edit-session snapshot; never contains member IDs.</summary>
public sealed record BenefitOfferSelectionSessionSnapshot(
    Guid SessionId, Guid? SelectionSetId, Guid? OwnerSellerId, string Currency, long SpecialPriceMinor, string Market,
    long BaseSetRevision, long Revision, int MemberCount, string State, DateTimeOffset ExpiresAt,
    DateTimeOffset? ClosedAt, long? CommittedSetRevision, bool ClearedBase = false);

/// <summary>Committed selection-set metadata; no membership IDs are included.</summary>
public sealed record BenefitOfferSelectionSetSnapshot(
    Guid SelectionSetId, Guid? OwnerSellerId, string Currency, long SpecialPriceMinor, string Market,
    int MemberCount, long Revision, DateTimeOffset UpdatedAt);

/// <summary>Normalized candidate predicate; mirrors server-side eligibility plus bounded SKU/price filters.</summary>
public sealed record BenefitOfferSelectionQuery(
    int Page, int PageSize, IReadOnlyList<string> SearchTerms, long? PriceMin, long? PriceMax);

/// <summary>One bounded page of eligible or selected offer IDs (at most 20) plus the page total.</summary>
public sealed record BenefitOfferSelectionPage(IReadOnlyList<Guid> OfferIds, int TotalCount, long Revision);

/// <summary>Authoritative matching count for a frozen predicate and its server fingerprint.</summary>
public sealed record BenefitOfferSelectionMatching(int MatchingCount, string Fingerprint);

/// <summary>Invalid-member reason counts relative to the set special price, currency, status and owner.</summary>
public sealed record BenefitOfferSelectionReasonCounts(
    int Missing, int StatusInactive, int SellerScope, int CurrencyMismatch, int PriceMissing, int PriceAboveOrEqual)
{
    public int Total => Missing + StatusInactive + SellerScope + CurrencyMismatch + PriceMissing + PriceAboveOrEqual;
}

/// <summary>Result of revalidating a committed set against a (possibly changed) special price.</summary>
public sealed record BenefitOfferSelectionRevalidation(
    bool Valid, int InvalidCount, BenefitOfferSelectionReasonCounts Reasons,
    BenefitOfferSelectionSetSnapshot Set);

/// <summary>
/// Benefit-target offer selection store. Eligibility is evaluated on the server over the offer and price
/// stores before pagination; the browser only ever receives bounded ID pages and counts.
/// </summary>
public interface IBenefitOfferSelectionStore
{
    Task<BenefitOfferSelectionSessionSnapshot> BeginSessionAsync(BenefitOfferSelectionScope scope, Guid requestId,
        Guid? selectionSetId, long? expectedSetRevision, string currency, long specialPriceMinor, CancellationToken token);
    Task<BenefitOfferSelectionSessionSnapshot> GetSessionAsync(BenefitOfferSelectionScope scope, Guid sessionId, CancellationToken token);
    Task<BenefitOfferSelectionSetSnapshot> GetSetAsync(BenefitOfferSelectionScope scope, Guid selectionSetId, CancellationToken token);
    Task<BenefitOfferSelectionPage> QueryCandidatesAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, BenefitOfferSelectionQuery query, CancellationToken token);
    Task<BenefitOfferSelectionPage> QuerySelectedAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, BenefitOfferSelectionQuery query, CancellationToken token);
    Task<IReadOnlyList<Guid>> ProbeAsync(BenefitOfferSelectionScope scope, Guid sessionId, long expectedRevision,
        IReadOnlyCollection<Guid> ids, CancellationToken token);
    Task<BenefitOfferSelectionMatching> PreviewMatchingAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, BenefitOfferSelectionQuery query, CancellationToken token);
    Task<BenefitOfferSelectionSessionSnapshot> ApplyDeltaAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, Guid operationId, IReadOnlyCollection<Guid> add, IReadOnlyCollection<Guid> remove, CancellationToken token);
    Task<BenefitOfferSelectionSessionSnapshot> SelectAllMatchingAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, Guid operationId, BenefitOfferSelectionQuery query, int expectedMatchingCount,
        string confirmedFingerprint, CancellationToken token);
    Task<BenefitOfferSelectionSessionSnapshot> ClearAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, Guid operationId, CancellationToken token);
    Task<BenefitOfferSelectionSessionSnapshot> ConfirmSessionAsync(BenefitOfferSelectionScope scope, Guid sessionId,
        long expectedRevision, CancellationToken token);
    Task CancelSessionAsync(BenefitOfferSelectionScope scope, Guid sessionId, long expectedRevision, CancellationToken token);
    Task<BenefitOfferSelectionRevalidation> RevalidateSetAsync(BenefitOfferSelectionScope scope, Guid selectionSetId,
        long expectedSetRevision, long specialPriceMinor, CancellationToken token);
    Task<BenefitOfferSelectionSetSnapshot> RemoveInvalidAsync(BenefitOfferSelectionScope scope, Guid selectionSetId,
        long expectedSetRevision, long specialPriceMinor, Guid operationId, CancellationToken token);
}
