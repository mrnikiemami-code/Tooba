using Microsoft.EntityFrameworkCore;
using Tooba.Catalog.Contracts;
using Tooba.Catalog.Contracts.Ports;
using Tooba.Catalog.Domain;
using Tooba.Catalog.Infrastructure.Persistence;

namespace Tooba.Catalog.Infrastructure.Directories;

/// <summary>Executes the Catalog portion of the gift Offer search on the authoritative Catalog tables.</summary>
public sealed class CatalogGiftOfferSearchLookup(CatalogDbContext db) : ICatalogGiftOfferSearchLookup
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>?> FindMatchingVariantIdsAsync(string search,
        IReadOnlyCollection<Guid>? scopedVariantIds, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(search) || search.Length > 200
            || scopedVariantIds?.Count > ICatalogGiftOfferSearchLookup.MaximumMatches) return null;
        if (scopedVariantIds is { Count: 0 }) return [];
        var term = search.Trim().ToLowerInvariant();
        var matchingTexts = db.LocalizedTexts.AsNoTracking()
            .Where(text => text.FieldKey == "name" && text.Value.ToLower().Contains(term));
        var products = matchingTexts.Where(text => text.OwnerKind == CatalogLocalizedOwnerKind.Product)
            .Select(text => text.OwnerId);
        var definitions = matchingTexts.Where(text => text.OwnerKind == CatalogLocalizedOwnerKind.AttributeDefinition)
            .Select(text => text.OwnerId);
        var options = matchingTexts.Where(text => text.OwnerKind == CatalogLocalizedOwnerKind.AttributeOption)
            .Select(text => text.OwnerId.ToString().Replace("-", "").ToLower());
        var attributeVariants = db.Set<CatalogVariantAttributeValue>().AsNoTracking()
            .Where(value => definitions.Contains(value.DefinitionId)
                || value.CanonicalValue.ToLower().Contains(term)
                || options.Contains(value.CanonicalValue.Replace("-", "").ToLower()))
            .Select(value => value.VariantId);
        var variants = db.Variants.AsNoTracking();
        if (scopedVariantIds is not null)
        {
            var scope = scopedVariantIds.Distinct().ToArray();
            variants = variants.Where(variant => scope.Contains(variant.VariantId));
        }
        var ids = await variants.Where(variant => products.Contains(variant.ProductId)
                || (variant.CatalogCodeSeam != null && variant.CatalogCodeSeam.ToLower().Contains(term))
                || attributeVariants.Contains(variant.VariantId))
            .OrderBy(variant => variant.VariantId).Select(variant => variant.VariantId)
            .Take(ICatalogGiftOfferSearchLookup.MaximumMatches + 1).ToArrayAsync(cancellationToken);
        return ids.Length > ICatalogGiftOfferSearchLookup.MaximumMatches ? null : ids;
    }
}
