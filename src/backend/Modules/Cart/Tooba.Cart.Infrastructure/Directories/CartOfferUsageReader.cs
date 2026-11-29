using Microsoft.EntityFrameworkCore;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Cart.Infrastructure.Persistence;

namespace Tooba.Cart.Infrastructure.Directories;

/// <summary>Cart owns this read; no foreign schema or other module DbContext is accessed.</summary>
internal sealed class CartOfferUsageReader(CartDbContext db) : ICartOfferUsageReader
{
    public Task<bool> HasObservedUsageAsync(Guid offerId, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT (EXISTS (SELECT 1 FROM cart.offer_usage_facts WHERE offer_id = {offerId})
                OR EXISTS (SELECT 1 FROM cart.cart_lines WHERE offer_id = {offerId})) AS "Value"
            """).SingleAsync(cancellationToken);
}
