using Microsoft.EntityFrameworkCore;
using Tooba.Catalog.Contracts.Ports;
using Tooba.Catalog.Domain.Categories;
using Tooba.Catalog.Domain.Enums;
using Tooba.Catalog.Infrastructure.Persistence;

namespace Tooba.Catalog.Infrastructure.Adapters;

/// <summary>مرجع مالک برای هویت خرید و مسیر اجداد؛ فقط ردیف‌های مرتبط با گونه‌های سبد خوانده می‌شوند.</summary>
public sealed class CatalogPromotionPurchaseFacts(CatalogDbContext db) : ICatalogPromotionPurchaseFacts
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, CatalogPromotionPurchaseFact>> ReadAsync(
        IReadOnlyCollection<Guid> variantIds, CancellationToken token)
    {
        var ids = variantIds.Distinct().ToArray();
        var result = new Dictionary<Guid, CatalogPromotionPurchaseFact>();
        foreach (var chunk in ids.Chunk(2000))
        {
            var rows = await (from v in db.Variants.AsNoTracking()
                              join p in db.Products.AsNoTracking() on v.ProductId equals p.ProductId
                              where chunk.Contains(v.VariantId)
                                  && v.Status == CatalogPublicationStatus.Published
                                  && p.Status == CatalogPublicationStatus.Published
                              select new
                              {
                                  v.VariantId, p.ProductId,
                                  BrandId = p.BrandId != null && db.Brands.Any(b => b.BrandId == p.BrandId
                                      && b.Status == CatalogPublicationStatus.Published) ? p.BrandId : null
                              }).ToArrayAsync(token);
            var products = rows.Select(x => x.ProductId).Distinct().ToArray();
            if (products.Length == 0) continue;
            var assignments = await db.ProductCategories.AsNoTracking()
                .Where(x => products.Contains(x.ProductId))
                .Select(x => new { x.ProductId, x.CategoryId }).ToArrayAsync(token);
            var byProduct = assignments.ToLookup(x => x.ProductId, x => x.CategoryId);
            var parents = new Dictionary<Guid, Guid?>();
            var pending = assignments.Select(x => x.CategoryId).Distinct().ToArray();
            // عمق درخت قرارداد Catalog است؛ تعداد query به تعداد خطوط وابسته نیست.
            for (var depth = 0; depth < CatalogCategoryTreeRules.MaxCategoryDepth && pending.Length != 0; depth++)
            {
                var layer = await db.Categories.AsNoTracking()
                    .Where(x => pending.Contains(x.CategoryId) && x.Status == CatalogPublicationStatus.Published)
                    .Select(x => new { x.CategoryId, x.ParentCategoryId }).ToArrayAsync(token);
                foreach (var node in layer) parents[node.CategoryId] = node.ParentCategoryId;
                pending = layer.Where(x => x.ParentCategoryId.HasValue)
                    .Select(x => x.ParentCategoryId!.Value).Distinct()
                    .Where(x => !parents.ContainsKey(x)).ToArray();
            }

            var categoryFacts = products.ToDictionary(product => product,
                product => CategoryScope(byProduct[product].ToHashSet(), parents));
            foreach (var row in rows)
            {
                var (direct, ancestors) = categoryFacts[row.ProductId];
                result.Add(row.VariantId, new(row.VariantId, row.ProductId, row.BrandId, direct, ancestors));
            }
        }
        return result;
    }

    private static (IReadOnlySet<Guid>? Direct, IReadOnlySet<Guid>? Ancestors) CategoryScope(
        HashSet<Guid> direct, IReadOnlyDictionary<Guid, Guid?> parents)
    {
        var ancestors = new HashSet<Guid>();
        foreach (var id in direct)
        {
            var path = new HashSet<Guid>();
            Guid? current = id;
            while (current is Guid node)
            {
                if (node == Guid.Empty || !path.Add(node) || path.Count > CatalogCategoryTreeRules.MaxCategoryDepth
                    || !parents.TryGetValue(node, out current)) return (null, null);
            }
            if (path.Count != CatalogCategoryTreeRules.ProductAssignableLevel) return (null, null);
            ancestors.UnionWith(path);
        }
        return (direct, ancestors);
    }
}
