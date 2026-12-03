using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Application.Brands.Models;
using Tooba.Catalog.Application.Brands.Ports;
using Tooba.Catalog.Domain;
using Tooba.Catalog.Infrastructure.Persistence;

namespace Tooba.Catalog.Infrastructure.Directories;

/// <summary>Focused Catalog persistence for the legacy, capped Admin brand-options picker.</summary>
public sealed class BrandOptionReader : IBrandOptionReader
{
    private readonly CatalogDbContext _db;

    /// <summary>Creates the reader.</summary>
    public BrandOptionReader(CatalogDbContext db) => _db = db;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<BrandOptionView>>> ListAsync(
        string? search,
        CancellationToken cancellationToken)
    {
        // Preserve the legacy label/fallback policy and 200-row contract. Large
        // selection grids use CatalogReferenceReader instead.
        var query = _db.Brands.AsNoTracking().Select(b => new
        {
            b.BrandId,
            b.Status,
            Name = _db.LocalizedTexts.AsNoTracking()
                .Where(t => t.OwnerKind == CatalogLocalizedOwnerKind.Brand
                    && t.FieldKey == "name" && t.OwnerId == b.BrandId)
                .OrderByDescending(t => t.Locale == "fa-IR")
                .ThenBy(t => t.Locale)
                .Select(t => t.Value).FirstOrDefault() ?? b.SlugSeam ?? "برند"
        });

        if (!string.IsNullOrWhiteSpace(search))
        {
            var needle = search.Trim().ToLowerInvariant();
            query = query.Where(b => b.Name.ToLower().Contains(needle));
        }

        var rows = await query.OrderBy(b => EF.Functions.Collate(b.Name, "C"))
            .ThenBy(b => b.BrandId).Take(200).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<BrandOptionView>>(
            rows.Select(b => new BrandOptionView(b.BrandId, b.Name, b.Status.ToString())).ToArray());
    }
}
