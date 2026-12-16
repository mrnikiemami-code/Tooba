#pragma warning disable CS1591
namespace Tooba.Catalog.Contracts.Ports;

/// <summary>Flat catalog-side scope constraint resolved inside Catalog's own schema.</summary>
public sealed record CatalogItemScopeVariantFilter(
    IReadOnlyCollection<Guid>? IncludeProductIds = null,
    IReadOnlyCollection<Guid>? ExcludeProductIds = null,
    IReadOnlyCollection<Guid>? IncludeVariantIds = null,
    IReadOnlyCollection<Guid>? ExcludeVariantIds = null,
    IReadOnlyCollection<Guid>? IncludeBrandIds = null,
    IReadOnlyCollection<Guid>? ExcludeBrandIds = null,
    IReadOnlyCollection<Guid>? IncludeCategoryIds = null,
    IReadOnlyCollection<Guid>? ExcludeCategoryIds = null);

/// <summary>Catalog-owned descriptive fact for one variant.</summary>
public sealed record CatalogItemScopeVariantFact(
    Guid VariantId,
    Guid ProductId,
    string ProductTitle,
    Guid? BrandId,
    IReadOnlyList<Guid> CategoryIds);

/// <summary>Distinct product summary for a variant set; names are included only when bounded to 20.</summary>
public sealed record CatalogItemScopeProductRow(Guid ProductId, string Name);
public sealed record CatalogItemScopeProductSummary(int Count, IReadOnlyList<CatalogItemScopeProductRow> Products);

/// <summary>Authoritative aggregate quantity precision over the full eligible variant/product set; null when unknown.</summary>
public sealed record CatalogItemScopeQuantityPrecision(int? MaxDecimalPlaces, bool Authoritative);

/// <summary>Bounded catalog reference candidate page (IDs only, never full lists).</summary>
public sealed record CatalogItemScopeCandidatePage(IReadOnlyList<Guid> Ids, int TotalCount, string Fingerprint);

/// <summary>Catalog-owned bounded read port used by item-scope resolution and selection modals.</summary>
public interface ICatalogItemScopeQuery
{
    Task<IReadOnlyList<Guid>> QueryVariantIdsAsync(CatalogItemScopeVariantFilter filter, CancellationToken token);
    Task<IReadOnlyList<CatalogItemScopeVariantFact>> GetVariantFactsAsync(IReadOnlyCollection<Guid> variantIds, string locale, CancellationToken token);
    Task<CatalogItemScopeProductSummary> SummarizeProductsAsync(IReadOnlyCollection<Guid> variantIds, string locale, CancellationToken token);
    Task<CatalogItemScopeQuantityPrecision> GetQuantityPrecisionAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken token);
    Task<IReadOnlyList<Guid>> SearchVariantIdsAsync(string term, int take, CancellationToken token);
    Task<CatalogItemScopeCandidatePage> QueryProductCandidatesAsync(IReadOnlyList<string> searchTerms, IReadOnlyCollection<Guid>? allowedProductIds, int page, int pageSize, string locale, CancellationToken token);
    Task<IReadOnlyList<Guid>> ListProductCandidateIdsAsync(IReadOnlyList<string> searchTerms, IReadOnlyCollection<Guid>? allowedProductIds, CancellationToken token);
    Task<CatalogItemScopeCandidatePage> QueryVariantCandidatesAsync(IReadOnlyList<string> searchTerms, IReadOnlyCollection<Guid>? allowedVariantIds, int page, int pageSize, string locale, CancellationToken token);
    Task<IReadOnlyList<Guid>> ListVariantCandidateIdsAsync(IReadOnlyList<string> searchTerms, IReadOnlyCollection<Guid>? allowedVariantIds, CancellationToken token);
    Task<IReadOnlyList<Guid>> ResolveProductVariantIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken token);
    Task<IReadOnlyList<Guid>> ResolveExistingProductIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken token);
    Task<IReadOnlyList<Guid>> ResolveExistingVariantIdsAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken token);
    Task<IReadOnlyDictionary<Guid, string>> GetProductNamesAsync(IReadOnlyCollection<Guid> productIds, string locale, CancellationToken token);
}
