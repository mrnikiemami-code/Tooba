using Microsoft.EntityFrameworkCore;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Pricing.Infrastructure.Persistence;

namespace Tooba.Pricing.Infrastructure.Adapters;

/// <summary>Pricing-owned SQL read; no Offer DbContext or cross-schema write.</summary>
public sealed class OfferPriceReferenceReader(PricingDbContext db) : IOfferPriceReferenceReader
{
    /// <inheritdoc />
    public Task<bool> HasPriceReferenceAsync(Guid offerId, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT (EXISTS (SELECT 1 FROM pricing.prices WHERE offer_id = {offerId})
                OR EXISTS (SELECT 1 FROM pricing.offer_price_changes WHERE offer_id = {offerId})) AS "Value"
            """).SingleAsync(cancellationToken);
}
