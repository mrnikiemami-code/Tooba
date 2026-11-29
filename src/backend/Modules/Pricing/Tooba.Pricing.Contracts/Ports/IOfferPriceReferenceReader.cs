namespace Tooba.Pricing.Contracts.Ports;

/// <summary>Pricing-owned durable reference check for an Offer identity.</summary>
public interface IOfferPriceReferenceReader
{
    /// <summary>Whether any current or historical price fact references the Offer.</summary>
    Task<bool> HasPriceReferenceAsync(Guid offerId, CancellationToken cancellationToken);
}
