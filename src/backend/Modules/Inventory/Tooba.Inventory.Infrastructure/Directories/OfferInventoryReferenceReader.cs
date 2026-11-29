using Microsoft.EntityFrameworkCore;
using Tooba.Inventory.Contracts.Availability;
using Tooba.Inventory.Infrastructure.Persistence;

namespace Tooba.Inventory.Infrastructure.Directories;

/// <summary>Inventory-owned SQL read; no Offer DbContext or cross-schema write.</summary>
public sealed class OfferInventoryReferenceReader(InventoryDbContext db) : IOfferInventoryReferenceReader
{
    /// <inheritdoc />
    public Task<bool> HasInventoryReferenceAsync(Guid offerId, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT (EXISTS (SELECT 1 FROM inventory.stock_positions WHERE offer_id = {offerId})
                OR EXISTS (SELECT 1 FROM inventory.offer_allocations WHERE offer_id = {offerId})
                OR EXISTS (SELECT 1 FROM inventory.offer_inventory_changes WHERE offer_id = {offerId})) AS "Value"
            """).SingleAsync(cancellationToken);
}
