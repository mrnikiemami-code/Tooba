namespace Tooba.Order.Contracts.Fulfillment;

/// <summary>
/// Order-owned durable reference check. Positive means a real order line still owns this Offer.
/// False is not proof of historical absence beyond the durable Order schema.
/// </summary>
public interface IOfferOrderReferenceReader
{
    /// <summary>Whether any durable order line references the Offer.</summary>
    Task<bool> HasOrderReferenceAsync(Guid offerId, CancellationToken cancellationToken);
}
