#pragma warning disable CS1591
using Tooba.Promotion.Domain.ValueObjects;
namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Committed server-owned selection reference for one direct item-scope kind.</summary>
public sealed record PromotionItemScopeSelectionRef(Guid SelectionSetId, long SetRevision, int MemberCount);

public sealed record PromotionItemScopeDirect(
    IReadOnlyList<Guid>? OfferIds,
    IReadOnlyList<Guid>? ProductIds,
    IReadOnlyList<Guid>? VariantIds,
    PromotionItemScopeSelectionRef? OfferSet,
    PromotionItemScopeSelectionRef? ProductSet,
    PromotionItemScopeSelectionRef? VariantSet, IReadOnlyList<ScopedBundleKey>? BundleRevisions = null);

public sealed record PromotionItemScopeSelector(
    string Kind,
    string? Operator,
    string? Field,
    string? LeafOperator,
    IReadOnlyList<string>? RefIds,
    string? From,
    string? To,
    string? Currency,
    IReadOnlyList<PromotionItemScopeSelector>? Children);

public sealed record PromotionItemScopeSpec(string Mode, PromotionItemScopeDirect? Direct, PromotionItemScopeSelector? Dynamic);

public sealed record PromotionItemScopeResolveRequest(
    Guid? OwnerSellerId, string Currency, string Locale, PromotionItemScopeSpec Scope, decimal? StrictlyAbovePrice = null);

public sealed record PromotionItemScopeProduct(Guid ProductId, string Name);

/// <summary>Verified whole-bundle base price in campaign minor units. Never derived from a component.</summary>
public sealed record PromotionItemScopeBundlePrice(Guid BundleId, long BundleRevision, Guid SellerId, long BasePriceMinor,
    string Currency, Guid PriceId, string CompositionFingerprint);

public sealed record PromotionItemScopeResult(
    string Status,
    IReadOnlyList<string> IssueCodes,
    string Fingerprint,
    int ProductCount,
    int OfferCount,
    int SellerCount,
    IReadOnlyList<PromotionItemScopeProduct> Products,
    IReadOnlyList<Guid> SellerIds,
    int? EligibleOfferCount,
    int? IneligibleOfferCount,
    int? QuantityDecimalPlaces = null, IReadOnlyList<PromotionItemScopeBundlePrice>? BundlePrices = null);

public sealed record PromotionItemScopeMatchedRequest(
    Guid? OwnerSellerId, string Currency, string Locale, PromotionItemScopeSpec Scope, string? Search, int Page);

public sealed record PromotionItemScopeMatchedRow(
    Guid OfferId, Guid ProductId, string ProductTitle, string? VariantLabel,
    Guid SellerId, string SellerName, string? SellerSku, decimal Amount, string Currency)
{
    /// <summary>Exact major-unit amount for consumers that must convert to integer minor units without JSON number rounding.</summary>
    public string AmountExact => Amount.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture);
}

public sealed record PromotionItemScopeMatchedResult(
    string Status, IReadOnlyList<string> IssueCodes, string Fingerprint,
    int TotalCount, int Page, int PageSize, IReadOnlyList<PromotionItemScopeMatchedRow> Rows);

public sealed record PromotionItemScopeEligibilityRequest(
    Guid? OwnerSellerId, string Currency, string Locale, PromotionItemScopeSpec Scope, decimal StrictlyAbovePrice);

public sealed record PromotionItemScopeSelectionCandidatePage(IReadOnlyList<Guid> Ids, int TotalCount, string Fingerprint);
public sealed record PromotionItemScopeSelectionMatching(int MatchingCount, string Fingerprint);

/// <summary>Bounded authoritative seller roster request for the campaign item scope (admin read-only view).</summary>
public sealed record PromotionItemScopeSellerRosterRequest(
    Guid? OwnerSellerId, string Currency, string Locale, PromotionItemScopeSpec Scope,
    string? Search, int Page);

/// <summary>One authoritative roster row: real Party identity, localized display name and participating roles.</summary>
public sealed record PromotionItemScopeSellerRosterRow(Guid SellerId, string DisplayName, IReadOnlyList<string> Roles);

/// <summary>A bounded page of the exact distinct eligible seller population, with an authoritative total.</summary>
public sealed record PromotionItemScopeSellerRosterResult(
    string Status, IReadOnlyList<string> IssueCodes, int TotalCount, int Page, int PageSize,
    IReadOnlyList<PromotionItemScopeSellerRosterRow> Rows);

/// <summary>Internal stored condition tree for recipient derivation. Set keys are Promotion-owned
/// copied identities, never browser-authored item-scope source references.</summary>
public sealed record PromotionStoredScopeSelector(string Kind, string? Operator, string? Field,
    string? LeafOperator, Guid? SelectionSetId, IReadOnlyList<string>? Codes,
    IReadOnlyList<PromotionStoredScopeSelector>? Children, PromotionSalePriceOperands? Price = null);

/// <summary>Probe exact stored set membership within the owning Promotion transaction.</summary>
public interface IPromotionStoredScopeProbe
{
    Task<bool> HasIntersectionAsync(IReadOnlyList<Guid> selectionSetIds, CancellationToken token);
    Task<IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>> ReadMatchesAsync(IReadOnlyCollection<Guid> candidateIds,
        CancellationToken token);
}

/// <summary>Internal eligibility proof over exactly the persisted Items scope; incomplete is never authority.</summary>
public sealed record PromotionQualificationScope(PromotionItemScopeSpec? Spec,
    IAsyncEnumerable<PromotionItemScopeDirect>? DirectBatches, PromotionStoredScopeSelector? StoredSelector,
    IPromotionStoredScopeProbe? Probe, IReadOnlyList<ScopedBundleKey>? BundleRevisions = null);
public sealed record PromotionQualificationProducts(bool Complete, IReadOnlyList<Guid> ProductIds);
/// <summary>Complete bounded price facts for the entire persisted paid scope, not a candidate page.</summary>
public sealed record PromotionScopedPriceProof(bool Complete, IReadOnlyList<ScopedPriceOfferFact> Offers,
    IReadOnlyList<ScopedPriceBundleFact>? Bundles = null);

/// <summary>Read-only exact bundle price preview for the authorized Items picker/matrix, never a save grant.</summary>
public sealed record PromotionBundlePriceReadRequest(Guid? OwnerSellerId, string Currency, IReadOnlyList<ScopedBundleKey>? BundleRevisions);
public sealed record PromotionBundlePriceReadRow(Guid BundleId, long BundleRevision, Guid SellerId, long BasePriceMinor, string Currency);
public sealed record PromotionBundlePriceReadResult(bool Complete, IReadOnlyList<PromotionBundlePriceReadRow> Rows);

/// <summary>Single server-side resolver for counts, matched rows, candidates and seller derivation.</summary>
public interface IPromotionItemScopeResolver
{
    Task<PromotionItemScopeResult> ResolveAsync(PromotionItemScopeResolveRequest request, CancellationToken token);
    /// <summary>Exact distinct eligible products, bounded by the owner qualification limit.</summary>
    Task<PromotionQualificationProducts> ReadQualificationProductsAsync(Guid? ownerSellerId, string? market,
        string currency, PromotionQualificationScope scope, CancellationToken token) =>
        Task.FromResult(new PromotionQualificationProducts(false, []));
    /// <summary>Catalog-owned display names for the already proved bounded qualification product IDs.</summary>
    Task<IReadOnlyDictionary<Guid, string>> ReadQualificationProductNamesAsync(IReadOnlyCollection<Guid> productIds,
        string culture, CancellationToken token) => Task.FromResult<IReadOnlyDictionary<Guid, string>>(
            new Dictionary<Guid, string>());
    /// <summary>Returns complete exact Offer price membership or incomplete, stopping on the 61st unique Offer.</summary>
    Task<PromotionScopedPriceProof> ReadScopedPriceOffersAsync(Guid? ownerSellerId, string? market, string currency,
        PromotionQualificationScope scope, CancellationToken token) =>
        Task.FromResult(new PromotionScopedPriceProof(false, []));
    /// <summary>Current exact whole-pack prices, restricted by the trusted owner and commerce context.</summary>
    Task<PromotionBundlePriceReadResult> ReadBundlePricesAsync(PromotionBundlePriceReadRequest request, CancellationToken token) =>
        Task.FromResult(new PromotionBundlePriceReadResult(false, []));
    /// <summary>Maximum authoritative effective decimal places across the complete eligible paid scope.</summary>
    Task<int?> ReadQuantityPrecisionAsync(Guid? ownerSellerId, string? market, string currency,
        PromotionQualificationScope scope, CancellationToken token) => Task.FromResult<int?>(null);
    Task<PromotionItemScopeMatchedResult> QueryMatchedAsync(PromotionItemScopeMatchedRequest request, CancellationToken token);
    Task<PromotionItemScopeSellerRosterResult> QuerySellerRosterAsync(PromotionItemScopeSellerRosterRequest request, CancellationToken token);
    /// <summary>Complete exact distinct eligible seller set for the authored scope (confirmation recipient snapshot).</summary>
    Task<IReadOnlyList<Guid>> ListAllEligibleSellerIdsAsync(Guid? ownerSellerId, string currency, PromotionItemScopeSpec scope, CancellationToken token);
    /// <summary>Exact union of bounded direct authored member batches. Every batch must be admitted; no partial result.</summary>
    async Task<IReadOnlyList<Guid>> ListEligibleSellersFromDirectBatchesAsync(Guid? ownerSellerId, string currency,
        IAsyncEnumerable<PromotionItemScopeDirect> batches, CancellationToken token)
    {
        var sellers = new HashSet<Guid>();
        await foreach (var batch in batches.WithCancellation(token))
            sellers.UnionWith(await ListAllEligibleSellerIdsAsync(ownerSellerId, currency,
                new PromotionItemScopeSpec("direct", batch, null), token));
        return sellers.OrderBy(x => x).ToArray();
    }

    /// <summary>Derives recipients from a large stored boolean tree without materializing its members.</summary>
    Task<IReadOnlyList<Guid>> ListEligibleSellersFromStoredDynamicAsync(Guid? ownerSellerId, string currency,
        PromotionStoredScopeSelector selector, IPromotionStoredScopeProbe probe, CancellationToken token) =>
        throw new NotSupportedException("Stored dynamic scope requires the owning resolver.");

    /// <summary>Validate exact stored dynamic shape and owner market before accepting typed price terms.</summary>
    Task RequireStoredSalePriceScopeAsync(string? market, string currency, PromotionStoredScopeSelector selector,
        IPromotionStoredScopeProbe probe, CancellationToken token) =>
        throw new NotSupportedException("Stored price scope requires the owning resolver.");

    /// <summary>Current seller-specific relevance of a bounded authored member page, not frozen consent or availability.</summary>
    Task<IReadOnlyList<Guid>?> ReadSellerRelevantScopeMembersAsync(Guid sellerId, string? market, string currency,
        string kind, IReadOnlyList<Guid> ids, CancellationToken token) =>
        Task.FromResult<IReadOnlyList<Guid>?>(null);

    Task<PromotionItemScopeResult> ResolvePriceEligibilityAsync(PromotionItemScopeEligibilityRequest request, CancellationToken token);
    Task<PromotionItemScopeSelectionCandidatePage> QuerySelectionCandidatesAsync(
        Guid? ownerSellerId, string currency, string kind, IReadOnlyList<string> searchTerms, int page, int pageSize, string locale, CancellationToken token);
    Task<PromotionItemScopeSelectionMatching> PreviewSelectionMatchingAsync(
        Guid? ownerSellerId, string currency, string kind, IReadOnlyList<string> searchTerms, CancellationToken token);
    Task<IReadOnlyList<Guid>> ListAllSelectionCandidateIdsAsync(
        Guid? ownerSellerId, string currency, string kind, IReadOnlyList<string> searchTerms, CancellationToken token);
    Task<IReadOnlyList<Guid>> FilterExistingCandidateIdsAsync(
        Guid? ownerSellerId, string currency, string kind, IReadOnlyCollection<Guid> ids, CancellationToken token);
    Task<IReadOnlyList<Guid>> SearchSelectedIdsAsync(
        Guid? ownerSellerId, string currency, string kind, IReadOnlyList<string> searchTerms, CancellationToken token);
}

/// <summary>Authenticated item-scope selection owner; null seller is the platform admin scope.</summary>
public sealed record PromotionItemScopeSelectionOwner(Guid? SellerPartyId);

public sealed record PromotionItemScopeSessionSnapshot(
    Guid SessionId, Guid? SelectionSetId, Guid? OwnerSellerId, string Kind, string Currency, string Market,
    long BaseSetRevision, long Revision, int MemberCount, string State, DateTimeOffset ExpiresAt,
    DateTimeOffset? ClosedAt, long? CommittedSetRevision, bool ClearedBase = false);

public sealed record PromotionItemScopeSelectionSetSnapshot(
    Guid SelectionSetId, Guid? OwnerSellerId, string Kind, string Currency, string Market,
    int MemberCount, long Revision, DateTimeOffset UpdatedAt);

public sealed record PromotionItemScopeSelectionQuery(int Page, int PageSize, IReadOnlyList<string> SearchTerms);
public sealed record PromotionItemScopeSelectionPage(IReadOnlyList<Guid> Ids, int TotalCount, long Revision);

/// <summary>Durable server-owned direct item scope membership; the browser never receives full ID arrays.</summary>
public interface IPromotionItemScopeSelectionStore
{
    Task<PromotionItemScopeSessionSnapshot> BeginSessionAsync(PromotionItemScopeSelectionOwner owner, Guid requestId,
        Guid? selectionSetId, long? expectedSetRevision, string kind, string currency, CancellationToken token);
    Task<PromotionItemScopeSessionSnapshot> GetSessionAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId, CancellationToken token);
    Task<PromotionItemScopeSelectionSetSnapshot> GetSetAsync(PromotionItemScopeSelectionOwner owner, Guid selectionSetId, CancellationToken token);
    Task<PromotionItemScopeSelectionPage> QuerySelectedAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
        long expectedRevision, IReadOnlyCollection<Guid>? filterIds, int page, int pageSize, CancellationToken token);
    Task<IReadOnlyList<Guid>> ProbeAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId, long expectedRevision,
        IReadOnlyCollection<Guid> ids, CancellationToken token);
    Task<PromotionItemScopeSessionSnapshot> ApplyDeltaAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
        long expectedRevision, Guid operationId, IReadOnlyCollection<Guid> add, IReadOnlyCollection<Guid> remove, CancellationToken token);
    Task<PromotionItemScopeSessionSnapshot> SelectAllMatchingAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
        long expectedRevision, Guid operationId, IReadOnlyCollection<Guid> matchingIds, CancellationToken token);
    Task<PromotionItemScopeSessionSnapshot> ClearAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
        long expectedRevision, Guid operationId, CancellationToken token);
    Task<PromotionItemScopeSessionSnapshot> ConfirmSessionAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
        long expectedRevision, CancellationToken token);
    Task CancelSessionAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId, long expectedRevision, CancellationToken token);
    Task<IReadOnlyList<Guid>> GetSetMemberIdsAsync(Guid? ownerSellerId, Guid selectionSetId, string kind, CancellationToken token);
}
