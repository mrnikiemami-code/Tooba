using Microsoft.EntityFrameworkCore;
using Tooba.Order.Contracts.Fulfillment;
using Tooba.Order.Infrastructure.Persistence;

namespace Tooba.Order.Infrastructure.Directories;

/// <summary>Order-owned SQL read; no Offer DbContext or cross-schema write.</summary>
public sealed class OfferOrderReferenceReader(OrderDbContext db) : IOfferOrderReferenceReader
{
    /// <inheritdoc />
    public Task<bool> HasOrderReferenceAsync(Guid offerId, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT 1 FROM "order".order_lines WHERE offer_id = {offerId}) AS "Value"
            """).SingleAsync(cancellationToken);
}
