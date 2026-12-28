namespace Tooba.Catalog.Contracts.Ports;

/// <summary>Catalog-owned durable bundle component reference lookup for the Offer deletion policy.</summary>
public interface ICatalogBundleOfferReferenceReader
{
    /// <summary>True when any historical or current immutable bundle revision references the Offer.</summary>
    Task<bool> HasBundleOfferReferenceAsync(Guid offerId, CancellationToken cancellationToken);
}
