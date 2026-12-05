using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Contracts.Checkout;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Adapters;

/// <summary>Promotion-owned SQL read; no Offer DbContext or cross-schema write.</summary>
public sealed class OfferPromotionReferenceReader(PromotionDbContext db) : IOfferPromotionReferenceReader
{
    /// <inheritdoc />
    public Task<bool> HasPromotionReferenceAsync(Guid offerId, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT (EXISTS (SELECT 1 FROM promotion.promotions WHERE offer_id = {offerId})
                OR EXISTS (SELECT 1 FROM promotion.merchandising_campaign_offers WHERE seller_offer_id = {offerId})) AS "Value"
            """).SingleAsync(cancellationToken);
}
