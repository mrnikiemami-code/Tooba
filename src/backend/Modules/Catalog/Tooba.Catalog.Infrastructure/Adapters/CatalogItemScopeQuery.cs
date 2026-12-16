#pragma warning disable CS1591
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tooba.Catalog.Contracts.Ports;
using Tooba.Catalog.Domain;
using Tooba.Catalog.Domain.Aggregates;
using Tooba.Catalog.Infrastructure.Persistence;

namespace Tooba.Catalog.Infrastructure.Adapters;

/// <summary>Catalog-owned bounded read queries for item-scope resolution. Reads only the Catalog schema.</summary>
public sealed class CatalogItemScopeQuery(CatalogDbContext db) : ICatalogItemScopeQuery
{
    private static readonly Guid[] EmptyIds = [];
    private const int ChunkSize = 2000;

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string LanguagePrefix(string locale)
    {
        var trimmed = locale.Trim();
        var dash = trimmed.IndexOf('-');
        return (dash > 0 ? trimmed[..dash] : trimmed) + "-";
    }

    private async Task<Dictionary<Guid, string>> ResolveNamesAsync(IReadOnlyCollection<Guid> ownerIds, CatalogLocalizedOwnerKind kind, string locale, CancellationToken token)
    {
        var result = new Dictionary<Guid, string>();
        var ids = ownerIds.Distinct().ToArray();
        if (ids.Length == 0) return result;
        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            var rows = await db.LocalizedTexts.AsNoTracking()
                .Where(x => x.OwnerKind == kind && chunk.Contains(x.OwnerId) && x.FieldKey == "name")
                .Select(x => new { x.OwnerId, x.Locale, x.Value })
                .ToListAsync(token);
            foreach (var group in rows.GroupBy(x => x.OwnerId))
            {
                result[group.Key] = group
                    .OrderByDescending(x => string.Equals(x.Locale, locale, StringComparison.OrdinalIgnoreCase))
                    .ThenByDescending(x => x.Locale.StartsWith(LanguagePrefix(locale), StringComparison.OrdinalIgnoreCase))
                    .ThenBy(x => x.Locale, StringComparer.Ordinal)
                    .Select(x => x.Value)
                    .First();
            }
        }
        return result;
    }

    public async Task<IReadOnlyList<Guid>> QueryVariantIdsAsync(CatalogItemScopeVariantFilter filter, CancellationToken token)
    {
        if (filter.IncludeProductIds is { Count: 0 } || filter.IncludeVariantIds is { Count: 0 }
            || filter.IncludeBrandIds is { Count: 0 } || filter.IncludeCategoryIds is { Count: 0 })
            return EmptyIds;
        var query = from v in db.Variants.AsNoTracking()
                    join p in db.Products.AsNoTracking() on v.ProductId equals p.ProductId
                    select new { v.VariantId, v.ProductId, p.BrandId };
        if (filter.IncludeVariantIds is { } includeVariants)
        {
            var ids = includeVariants.Distinct().ToArray();
            query = query.Where(x => ids.Contains(x.VariantId));
        }
        if (filter.ExcludeVariantIds is { Count: > 0 } excludeVariants)
        {
            var ids = excludeVariants.Distinct().ToArray();
            query = query.Where(x => !ids.Contains(x.VariantId));
        }
        if (filter.IncludeProductIds is { } includeProducts)
        {
            var ids = includeProducts.Distinct().ToArray();
            query = query.Where(x => ids.Contains(x.ProductId));
        }
        if (filter.ExcludeProductIds is { Count: > 0 } excludeProducts)
        {
            var ids = excludeProducts.Distinct().ToArray();
            query = query.Where(x => !ids.Contains(x.ProductId));
        }
        if (filter.IncludeBrandIds is { } includeBrands)
        {
            var ids = includeBrands.Distinct().ToArray();
            query = query.Where(x => x.BrandId != null && ids.Contains(x.BrandId.Value));
        }
        if (filter.ExcludeBrandIds is { Count: > 0 } excludeBrands)
        {
            var ids = excludeBrands.Distinct().ToArray();
            query = query.Where(x => x.BrandId == null || !ids.Contains(x.BrandId.Value));
        }
        if (filter.IncludeCategoryIds is { } includeCategories)
        {
            var ids = includeCategories.Distinct().ToArray();
            query = query.Where(x => db.ProductCategories.AsNoTracking().Any(pc => pc.ProductId == x.ProductId && ids.Contains(pc.CategoryId)));
        }
        if (filter.ExcludeCategoryIds is { Count: > 0 } excludeCategories)
        {
            var ids = excludeCategories.Distinct().ToArray();
            query = query.Where(x => !db.ProductCategories.AsNoTracking().Any(pc => pc.ProductId == x.ProductId && ids.Contains(pc.CategoryId)));
        }
        return await query.Select(x => x.VariantId).Distinct().OrderBy(id => id).ToListAsync(token);
    }

    public async Task<IReadOnlyList<CatalogItemScopeVariantFact>> GetVariantFactsAsync(IReadOnlyCollection<Guid> variantIds, string locale, CancellationToken token)
    {
        var ids = variantIds.Distinct().ToArray();
        if (ids.Length == 0) return [];
        var rows = new List<(Guid VariantId, Guid ProductId, Guid? BrandId)>();
        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            var part = await (from v in db.Variants.AsNoTracking()
                              join p in db.Products.AsNoTracking() on v.ProductId equals p.ProductId
                              where chunk.Contains(v.VariantId)
                              select new { v.VariantId, v.ProductId, p.BrandId }).ToListAsync(token);
            rows.AddRange(part.Select(x => (x.VariantId, x.ProductId, x.BrandId)));
        }
        var productIds = rows.Select(x => x.ProductId).Distinct().ToArray();
        var names = await ResolveNamesAsync(productIds, CatalogLocalizedOwnerKind.Product, locale, token);
        var categories = new Dictionary<Guid, List<Guid>>();
        foreach (var chunk in productIds.Chunk(ChunkSize))
        {
            var part = await db.ProductCategories.AsNoTracking()
                .Where(x => chunk.Contains(x.ProductId))
                .Select(x => new { x.ProductId, x.CategoryId }).ToListAsync(token);
            foreach (var row in part)
            {
                if (!categories.TryGetValue(row.ProductId, out var list)) categories[row.ProductId] = list = [];
                list.Add(row.CategoryId);
            }
        }
        return rows.Select(x => new CatalogItemScopeVariantFact(
            x.VariantId, x.ProductId, names.GetValueOrDefault(x.ProductId) ?? "",
            x.BrandId, categories.TryGetValue(x.ProductId, out var list) ? list : EmptyIds)).ToArray();
    }

    public async Task<CatalogItemScopeProductSummary> SummarizeProductsAsync(IReadOnlyCollection<Guid> variantIds, string locale, CancellationToken token)
    {
        var ids = variantIds.Distinct().ToArray();
        if (ids.Length == 0) return new CatalogItemScopeProductSummary(0, []);
        HashSet<Guid> productIds;
        if (ids.Length > ChunkSize)
        {
            var all = await db.Variants.AsNoTracking().Where(x => ids.Contains(x.VariantId)).Select(x => x.ProductId).Distinct().ToListAsync(token);
            productIds = all.ToHashSet();
        }
        else
        {
            productIds = new HashSet<Guid>();
            foreach (var chunk in ids.Chunk(ChunkSize))
            {
                var part = await db.Variants.AsNoTracking()
                    .Where(x => chunk.Contains(x.VariantId))
                    .Select(x => x.ProductId).Distinct().ToListAsync(token);
                productIds.UnionWith(part);
            }
        }
        if (productIds.Count == 0) return new CatalogItemScopeProductSummary(0, []);
        if (productIds.Count > 50) return new CatalogItemScopeProductSummary(productIds.Count, []);
        var names = await ResolveNamesAsync(productIds, CatalogLocalizedOwnerKind.Product, locale, token);
        var rows = productIds
            .Select(id => new CatalogItemScopeProductRow(id, names.GetValueOrDefault(id) ?? ""))
            .OrderBy(x => x.Name, StringComparer.Ordinal).ThenBy(x => x.ProductId)
            .ToArray();
        return new CatalogItemScopeProductSummary(productIds.Count, rows);
    }

    public async Task<CatalogItemScopeQuantityPrecision> GetQuantityPrecisionAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken token)
    {
        static CatalogItemScopeQuantityPrecision Unknown() => new(null, false);
        var ids = variantIds.Distinct().ToArray();
        if (ids.Length == 0) return new CatalogItemScopeQuantityPrecision(0, true);

        var productIds = new HashSet<Guid>();
        var matchedVariants = 0;
        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            var part = await db.Variants.AsNoTracking()
                .Where(x => chunk.Contains(x.VariantId))
                .Select(x => new { x.VariantId, x.ProductId }).ToListAsync(token);
            matchedVariants += part.Count;
            foreach (var row in part) productIds.Add(row.ProductId);
        }
        if (matchedVariants != ids.Length) return Unknown();
        if (productIds.Count == 0) return new CatalogItemScopeQuantityPrecision(0, true);

        var products = new List<(Guid ProductId, Guid UnitOfMeasureId, int DecimalPlaces, decimal? Step)>();
        foreach (var chunk in productIds.Chunk(ChunkSize))
        {
            var part = await db.Products.AsNoTracking()
                .Where(x => chunk.Contains(x.ProductId))
                .Select(x => new { x.ProductId, x.UnitOfMeasureId, x.QuantityDecimalPlaces, x.QuantityStep })
                .ToListAsync(token);
            products.AddRange(part.Select(x => (x.ProductId, x.UnitOfMeasureId, x.QuantityDecimalPlaces, x.QuantityStep)));
        }
        if (products.Count != productIds.Count) return Unknown();

        var unitIds = products.Select(x => x.UnitOfMeasureId).Distinct().ToArray();
        if (unitIds.Length == 0 || unitIds.Contains(Guid.Empty)) return Unknown();
        var foundUnits = 0;
        foreach (var chunk in unitIds.Chunk(ChunkSize))
        {
            foundUnits += await db.UnitsOfMeasure.AsNoTracking()
                .Where(x => chunk.Contains(x.UnitOfMeasureId))
                .Select(x => x.UnitOfMeasureId).CountAsync(token);
        }
        if (foundUnits != unitIds.Length) return Unknown();

        var maxPlaces = 0;
        foreach (var product in products)
        {
            if (product.DecimalPlaces is < 0 or > 6) return Unknown();
            var effective = product.DecimalPlaces;
            if (product.Step is { } step)
            {
                if (step <= 0) return Unknown();
                var scale = BitConverter.GetBytes(decimal.GetBits(step)[3])[2];
                if (scale > product.DecimalPlaces) return Unknown();
                effective = Math.Min(effective, scale);
            }
            if (effective > maxPlaces) maxPlaces = effective;
        }
        return new CatalogItemScopeQuantityPrecision(maxPlaces, true);
    }

    public async Task<IReadOnlyList<Guid>> SearchVariantIdsAsync(string term, int take, CancellationToken token)
    {
        var needle = term.Trim().ToLowerInvariant();
        if (needle.Length == 0 || take < 1) return EmptyIds;
        var capped = Math.Min(take, 2000);
        var names = db.LocalizedTexts.AsNoTracking().Where(t => t.FieldKey == "name" && t.OwnerKind == CatalogLocalizedOwnerKind.Product);
        var query = from variant in db.Variants.AsNoTracking()
                    join product in db.Products.AsNoTracking() on variant.ProductId equals product.ProductId
                    let name = names.Where(t => t.OwnerId == product.ProductId)
                        .OrderByDescending(t => t.Locale.StartsWith("fa"))
                        .ThenBy(t => t.Locale).Select(t => t.Value).FirstOrDefault() ?? ""
                    where name.ToLower().Contains(needle)
                        || (variant.CatalogCodeSeam != null && variant.CatalogCodeSeam.ToLower().Contains(needle))
                    orderby variant.VariantId
                    select variant.VariantId;
        return await query.Take(capped).ToListAsync(token);
    }

    private IQueryable<NamedCandidate> ProductCandidateQuery(IReadOnlyList<string> terms, string locale, IReadOnlyCollection<Guid>? allowedIds)
    {
        var names = db.LocalizedTexts.AsNoTracking().Where(t => t.FieldKey == "name" && t.OwnerKind == CatalogLocalizedOwnerKind.Product);
        var language = LanguagePrefix(locale);
        var source = db.Products.AsNoTracking().Where(x => x.Status == CatalogPublicationStatus.Published);
        if (allowedIds is not null) { var allowed = allowedIds.Distinct().ToArray(); source = source.Where(x => allowed.Contains(x.ProductId)); }
        foreach (var term in terms.Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0))
        {
            var needle = term;
            source = source.Where(x => names.Any(t => t.OwnerId == x.ProductId && t.Value.ToLower().Contains(needle))
                || (x.SlugSeam != null && x.SlugSeam.ToLower().Contains(needle)));
        }
        return source.OrderBy(x => x.SlugSeam).ThenBy(x => x.ProductId).Select(x => new NamedCandidate(
                x.ProductId,
                names.Where(t => t.OwnerId == x.ProductId)
                    .OrderByDescending(t => t.Locale == locale).ThenByDescending(t => t.Locale.StartsWith(language))
                    .ThenBy(t => t.Locale).Select(t => t.Value).FirstOrDefault() ?? "",
                x.SlugSeam ?? ""));
    }

    private IQueryable<NamedCandidate> VariantCandidateQuery(IReadOnlyList<string> terms, string locale, IReadOnlyCollection<Guid>? allowedIds)
    {
        var names = db.LocalizedTexts.AsNoTracking().Where(t => t.FieldKey == "name" && t.OwnerKind == CatalogLocalizedOwnerKind.Product);
        var language = LanguagePrefix(locale);
        var source = from variant in db.Variants.AsNoTracking()
                     join product in db.Products.AsNoTracking() on variant.ProductId equals product.ProductId
                     where product.Status == CatalogPublicationStatus.Published && variant.Status == CatalogPublicationStatus.Published
                     select variant;
        if (allowedIds is not null) { var allowed = allowedIds.Distinct().ToArray(); source = source.Where(x => allowed.Contains(x.VariantId)); }
        foreach (var term in terms.Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0))
        {
            var needle = term;
            source = source.Where(x => names.Any(t => t.OwnerId == x.ProductId && t.Value.ToLower().Contains(needle))
                || (x.CatalogCodeSeam != null && x.CatalogCodeSeam.ToLower().Contains(needle)));
        }
        return source.OrderBy(x => x.CatalogCodeSeam).ThenBy(x => x.VariantId).Select(x => new NamedCandidate(
                x.VariantId,
                names.Where(t => t.OwnerId == x.ProductId)
                    .OrderByDescending(t => t.Locale == locale).ThenByDescending(t => t.Locale.StartsWith(language))
                    .ThenBy(t => t.Locale).Select(t => t.Value).FirstOrDefault() ?? "",
                x.CatalogCodeSeam ?? ""));
    }

    private sealed record NamedCandidate(Guid Id, string Name, string Code);

    public async Task<CatalogItemScopeCandidatePage> QueryProductCandidatesAsync(IReadOnlyList<string> searchTerms, IReadOnlyCollection<Guid>? allowedProductIds, int page, int pageSize, string locale, CancellationToken token)
    {
        if (page < 1 || page > 100000 || pageSize < 1 || pageSize > 20) throw new ArgumentOutOfRangeException(nameof(pageSize));
        if (allowedProductIds is { Count: 0 }) return new CatalogItemScopeCandidatePage([], 0, Hash("product|empty"));
        var query = ProductCandidateQuery(searchTerms, locale, allowedProductIds);
        var total = await query.CountAsync(token);
        var ids = await query.Skip((page - 1) * pageSize).Take(pageSize).Select(x => x.Id).ToListAsync(token);
        var key = "product|" + string.Join('', searchTerms.Select(t => t.Trim().ToLowerInvariant())) + "|" + total;
        return new CatalogItemScopeCandidatePage(ids, total, Hash(key));
    }

    public async Task<IReadOnlyList<Guid>> ListProductCandidateIdsAsync(IReadOnlyList<string> searchTerms, IReadOnlyCollection<Guid>? allowedProductIds, CancellationToken token)
    {
        if (allowedProductIds is { Count: 0 }) return EmptyIds;
        var query = ProductCandidateQuery(searchTerms, "fa-IR", allowedProductIds);
        return await query.Select(x => x.Id).ToListAsync(token);
    }

    public async Task<CatalogItemScopeCandidatePage> QueryVariantCandidatesAsync(IReadOnlyList<string> searchTerms, IReadOnlyCollection<Guid>? allowedVariantIds, int page, int pageSize, string locale, CancellationToken token)
    {
        if (page < 1 || page > 100000 || pageSize < 1 || pageSize > 20) throw new ArgumentOutOfRangeException(nameof(pageSize));
        if (allowedVariantIds is { Count: 0 }) return new CatalogItemScopeCandidatePage([], 0, Hash("variant|empty"));
        var query = VariantCandidateQuery(searchTerms, locale, allowedVariantIds);
        var total = await query.CountAsync(token);
        var ids = await query.Skip((page - 1) * pageSize).Take(pageSize).Select(x => x.Id).ToListAsync(token);
        var key = "variant|" + string.Join('', searchTerms.Select(t => t.Trim().ToLowerInvariant())) + "|" + total;
        return new CatalogItemScopeCandidatePage(ids, total, Hash(key));
    }

    public async Task<IReadOnlyList<Guid>> ListVariantCandidateIdsAsync(IReadOnlyList<string> searchTerms, IReadOnlyCollection<Guid>? allowedVariantIds, CancellationToken token)
    {
        if (allowedVariantIds is { Count: 0 }) return EmptyIds;
        var query = VariantCandidateQuery(searchTerms, "fa-IR", allowedVariantIds);
        return await query.Select(x => x.Id).ToListAsync(token);
    }

    public async Task<IReadOnlyList<Guid>> ResolveProductVariantIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken token)
    {
        var ids = productIds.Distinct().ToArray();
        if (ids.Length == 0) return EmptyIds;
        var result = new HashSet<Guid>();
        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            var part = await db.Variants.AsNoTracking().Where(x => chunk.Contains(x.ProductId)).Select(x => x.VariantId).ToListAsync(token);
            result.UnionWith(part);
        }
        return result.OrderBy(x => x).ToArray();
    }

    public async Task<IReadOnlyList<Guid>> ResolveExistingProductIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken token)
    {
        var ids = productIds.Distinct().ToArray();
        if (ids.Length == 0) return EmptyIds;
        var result = new HashSet<Guid>();
        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            var part = await db.Products.AsNoTracking().Where(x => chunk.Contains(x.ProductId)).Select(x => x.ProductId).ToListAsync(token);
            result.UnionWith(part);
        }
        return result.OrderBy(x => x).ToArray();
    }

    public async Task<IReadOnlyList<Guid>> ResolveExistingVariantIdsAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken token)
    {
        var ids = variantIds.Distinct().ToArray();
        if (ids.Length == 0) return EmptyIds;
        var result = new HashSet<Guid>();
        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            var part = await db.Variants.AsNoTracking().Where(x => chunk.Contains(x.VariantId)).Select(x => x.VariantId).ToListAsync(token);
            result.UnionWith(part);
        }
        return result.OrderBy(x => x).ToArray();
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetProductNamesAsync(IReadOnlyCollection<Guid> productIds, string locale, CancellationToken token) =>
        await ResolveNamesAsync(productIds, CatalogLocalizedOwnerKind.Product, locale, token);
}
