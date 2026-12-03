using Microsoft.EntityFrameworkCore;
using Tooba.Catalog.Application.References;
using Tooba.Catalog.Domain;
using Tooba.Catalog.Infrastructure.Persistence;

namespace Tooba.Catalog.Infrastructure.Directories;

/// <summary>SQL-filtered and paged reference queries; no full category tree, metrics or entity graph.</summary>
public sealed class CatalogReferenceReader(CatalogDbContext db) : ICatalogReferenceReader
{
    /// <inheritdoc />
    public async Task<CatalogReferencePage> QueryAsync(CatalogReferenceQuery request, CancellationToken token)
    {
        var locale = request.Locale.Trim();
        var language = locale.Split('-')[0] + "-";
        var texts = db.LocalizedTexts.AsNoTracking().Where(x => x.FieldKey == "name");
        var query = request.Kind switch
        {
            "brand" => db.Brands.AsNoTracking().Select(x => new {
                Id = x.BrandId,
                Name = texts.Where(t => t.OwnerKind == CatalogLocalizedOwnerKind.Brand && t.OwnerId == x.BrandId)
                    .OrderByDescending(t => t.Locale == locale).ThenByDescending(t => t.Locale.StartsWith(language))
                    .ThenBy(t => t.Locale).Select(t => t.Value).FirstOrDefault() ?? x.SlugSeam ?? "",
                Code = x.SlugSeam ?? "", ParentId = (Guid?)null }),
            "category" => db.Categories.AsNoTracking().Select(x => new {
                Id = x.CategoryId,
                Name = db.CategoryTranslations.AsNoTracking().Where(t => t.CategoryId == x.CategoryId)
                    .OrderByDescending(t => t.Locale == locale).ThenByDescending(t => t.Locale.StartsWith(language))
                    .ThenBy(t => t.Locale).Select(t => t.Name).FirstOrDefault() ?? "",
                Code = db.CategoryTranslations.AsNoTracking().Where(t => t.CategoryId == x.CategoryId)
                    .OrderByDescending(t => t.Locale == locale).ThenByDescending(t => t.Locale.StartsWith(language))
                    .ThenBy(t => t.Locale).Select(t => t.Slug).FirstOrDefault() ?? "", ParentId = x.ParentCategoryId }),
            "product" => db.Products.AsNoTracking().Where(x => x.Status == CatalogPublicationStatus.Published)
                .Select(x => new { Id = x.ProductId,
                    Name = texts.Where(t => t.OwnerKind == CatalogLocalizedOwnerKind.Product && t.OwnerId == x.ProductId)
                        .OrderByDescending(t => t.Locale == locale).ThenByDescending(t => t.Locale.StartsWith(language))
                        .ThenBy(t => t.Locale).Select(t => t.Value).FirstOrDefault() ?? "", Code = "", ParentId = (Guid?)null }),
            "variant" => from variant in db.Variants.AsNoTracking()
                         join product in db.Products.AsNoTracking() on variant.ProductId equals product.ProductId
                         where product.Status == CatalogPublicationStatus.Published && variant.Status == CatalogPublicationStatus.Published
                         select new { Id = variant.VariantId,
                             Name = texts.Where(t => t.OwnerKind == CatalogLocalizedOwnerKind.Product && t.OwnerId == product.ProductId)
                                 .OrderByDescending(t => t.Locale == locale).ThenByDescending(t => t.Locale.StartsWith(language))
                                 .ThenBy(t => t.Locale).Select(t => t.Value).FirstOrDefault() ?? "",
                             Code = variant.CatalogCodeSeam ?? "", ParentId = (Guid?)product.ProductId },
            _ => throw new ArgumentOutOfRangeException(nameof(request))
        };
        if (request.IncludeIds is not null)
        {
            var ids = request.IncludeIds.Distinct().ToArray();
            query = query.Where(x => ids.Contains(x.Id));
        }
        else if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLowerInvariant();
            query = query.Where(x => x.Name.ToLower().Contains(term) || x.Code.ToLower().Contains(term));
        }
        var total = await query.CountAsync(token);
        var rows = await query.OrderBy(x => x.Name).ThenBy(x => x.Code).ThenBy(x => x.Id)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToListAsync(token);
        return new CatalogReferencePage(rows.Select(x => new CatalogReferenceRow(x.Id,
            string.Join(" · ", new[] { x.Name, x.Code }.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct()), x.ParentId)).ToArray(), total);
    }

}
