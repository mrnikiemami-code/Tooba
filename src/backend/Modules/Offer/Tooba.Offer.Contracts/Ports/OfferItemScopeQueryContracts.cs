#pragma warning disable CS1591
namespace Tooba.Offer.Contracts.Ports;

/// <summary>Server-side constraint for active Offers participating in promotion item scopes.</summary>
public sealed record OfferItemScopeFilter(
    IReadOnlyCollection<Guid>? SellerIds = null,
    IReadOnlyCollection<Guid>? ExcludeSellerIds = null,
    IReadOnlyCollection<Guid>? VariantIds = null,
    IReadOnlyCollection<Guid>? ExcludeVariantIds = null,
    IReadOnlyCollection<Guid>? OfferIds = null,
    string? Channel = null,
    IReadOnlyList<string>? SearchTerms = null,
    IReadOnlyCollection<Guid>? SearchVariantIds = null,
    IReadOnlyCollection<Guid>? SearchSellerIds = null);

/// <summary>Bounded active Offer identity row; no prices or catalog joins.</summary>
public sealed record OfferItemScopeRow(
    Guid OfferId,
    Guid CatalogVariantId,
    Guid SellerPartyId,
    string? SellerSku,
    string Channel);

public sealed record OfferItemScopeCounts(int OfferCount, int SellerCount, int VariantCount);
public sealed record OfferItemScopePage(IReadOnlyList<OfferItemScopeRow> Rows, OfferItemScopeCounts Counts);

/// <summary>Authoritative, stable-ordered page over the exact distinct in-scope seller population.</summary>
public sealed record OfferSellerRosterPage(IReadOnlyList<Guid> SellerIds, int TotalCount);

/// <summary>Offer-owned bounded read port for item-scope resolution. Reads only the Offer schema.</summary>
public interface IOfferItemScopeQueryGateway
{
    Task<OfferItemScopePage> QueryActiveAsync(OfferItemScopeFilter filter, int page, int pageSize, CancellationToken token);
    Task<OfferItemScopeCounts> CountActiveAsync(OfferItemScopeFilter filter, CancellationToken token);
    Task<IReadOnlyList<OfferItemScopeRow>> ListActiveAsync(OfferItemScopeFilter filter, CancellationToken token);
    Task<IReadOnlyList<Guid>> ListOfferIdsAsync(OfferItemScopeFilter filter, int? take, CancellationToken token);
    Task<IReadOnlyList<Guid>> ListDistinctVariantIdsAsync(OfferItemScopeFilter filter, CancellationToken token);
    Task<IReadOnlyList<Guid>> ListDistinctSellerIdsAsync(OfferItemScopeFilter filter, int take, CancellationToken token);
    /// <summary>
    /// Pages the exact distinct seller population in stable <c>SellerPartyId</c> order. An optional
    /// restriction (e.g. localized-name search hits) narrows the population without ever inflating the
    /// reported total. This is the only authoritative way to enumerate more than the legacy take-limit.
    /// </summary>
    Task<OfferSellerRosterPage> QueryDistinctSellerIdsPagedAsync(OfferItemScopeFilter filter,
        IReadOnlyCollection<Guid>? restrictToSellerIds, int page, int pageSize, CancellationToken token);
    /// <summary>Enumerates the complete exact distinct seller population in stable order (confirmation snapshot).</summary>
    Task<IReadOnlyList<Guid>> ListAllDistinctSellerIdsAsync(OfferItemScopeFilter filter, CancellationToken token);
}
