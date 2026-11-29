namespace Tooba.Inventory.Contracts.Availability;

/// <summary>Inventory-owned durable reference check for an Offer identity.</summary>
public interface IOfferInventoryReferenceReader
{
    /// <summary>Whether any stock position, allocation or inventory change references the Offer.</summary>
    Task<bool> HasInventoryReferenceAsync(Guid offerId, CancellationToken cancellationToken);
}
