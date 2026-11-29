namespace Tooba.Promotion.Contracts.Checkout;

/// <summary>Promotion-owned durable reference check for an Offer identity.</summary>
public interface IOfferPromotionReferenceReader
{
    /// <summary>Whether any promotion fact references the Offer.</summary>
    Task<bool> HasPromotionReferenceAsync(Guid offerId, CancellationToken cancellationToken);
}
