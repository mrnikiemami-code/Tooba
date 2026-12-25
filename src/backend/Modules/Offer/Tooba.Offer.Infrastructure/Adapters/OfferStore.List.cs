using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts.Ports;
using Tooba.Offer.Contracts.Errors;
using Tooba.Offer.Application.Offers.Ports;
using Tooba.Offer.Domain.ValueObjects;

namespace Tooba.Offer.Infrastructure.Adapters;

public sealed partial class OfferStore
{
    /// <inheritdoc />
    public async Task<OfferListPage> QueryAsync(OfferListCriteria criteria, CancellationToken cancellationToken)
    {
        var source = db.Offers.AsNoTracking()
            .Where(x => x.Status != OfferStatus.Archived);
        if (criteria.IncludeIds is not null)
        {
            var ids = criteria.IncludeIds.Distinct().ToArray();
            source = source.Where(x => ids.Contains(x.OfferId));
        }
        if (criteria.SellerPartyId is Guid sellerId)
        {
            source = source.Where(x => x.SellerPartyId == sellerId);
        }
        if (!string.IsNullOrWhiteSpace(criteria.Status)
            && Enum.TryParse<OfferStatus>(criteria.Status, ignoreCase: true, out var status))
        {
            source = source.Where(x => x.Status == status);
        }

        if (criteria.SaleCapableOnly)
        {
            source = source.Where(x => x.SaleCapable && x.Status == OfferStatus.Active);
        }
        if (criteria.GiftCapableOnly)
        {
            source = source.Where(x => x.GiftCapable && x.Status == OfferStatus.Active);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var term = criteria.Search.Trim().ToLowerInvariant();
            if (criteria.GiftCapableOnly)
            {
                // Bound owner-to-owner identity exchange, not page-sized local title filtering.
                // First narrow the scoped, active gift-capability Offer universe.
                var scoped = await source.Select(x => x.CatalogVariantId).Distinct().OrderBy(id => id)
                    .Take(ICatalogGiftOfferSearchLookup.MaximumMatches + 1).ToArrayAsync(cancellationToken);
                if (giftSearch is null) throw new SemanticException(new SemanticError(OfferErrorCodes.ReferenceRequestInvalid));
                var matching = await giftSearch.FindMatchingVariantIdsAsync(term,
                    scoped.Length <= ICatalogGiftOfferSearchLookup.MaximumMatches ? scoped : null, cancellationToken);
                if (matching is null || matching.Count > ICatalogGiftOfferSearchLookup.MaximumMatches)
                    throw new SemanticException(new SemanticError(OfferErrorCodes.ReferenceRequestInvalid));
                var variants = matching.Distinct().ToArray();
                source = source.Where(x => variants.Contains(x.CatalogVariantId)
                    || (x.SellerSku != null && x.SellerSku.ToLower().Contains(term)));
            }
            else
                source = source.Where(x => x.SellerSku != null && x.SellerSku.ToLower().Contains(term));
        }

        var total = await source.CountAsync(cancellationToken);
        source = criteria.SortField?.Trim().ToLowerInvariant() switch
        {
            "sellersku" => criteria.SortDescending
                ? source.OrderByDescending(x => x.SellerSku).ThenByDescending(x => x.OfferId)
                : source.OrderBy(x => x.SellerSku).ThenByDescending(x => x.OfferId),
            "status" => criteria.SortDescending
                ? source.OrderByDescending(x => x.Status).ThenByDescending(x => x.OfferId)
                : source.OrderBy(x => x.Status).ThenByDescending(x => x.OfferId),
            "lastupdatedat" or "updatedat" => criteria.SortDescending
                ? source.OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.OfferId)
                : source.OrderBy(x => x.UpdatedAt).ThenByDescending(x => x.OfferId),
            _ => source.OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.OfferId),
        };
        var items = await source
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .ToListAsync(cancellationToken);
        return new OfferListPage(items, total, criteria.Page, criteria.PageSize);
    }
}

