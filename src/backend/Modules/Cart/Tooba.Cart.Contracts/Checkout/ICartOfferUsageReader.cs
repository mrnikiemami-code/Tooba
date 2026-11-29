namespace Tooba.Cart.Contracts.Checkout;

/// <summary>
/// Positive-only evidence of an Offer reference observed by Cart. False is not proof of
/// historical absence and does not authorize physical deletion; no concurrency lease is held.
/// </summary>
public interface ICartOfferUsageReader
{
    Task<bool> HasObservedUsageAsync(Guid offerId, CancellationToken cancellationToken);
}
