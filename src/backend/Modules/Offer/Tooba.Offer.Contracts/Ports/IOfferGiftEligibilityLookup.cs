using Tooba.Offer.Contracts.Dtos;

namespace Tooba.Offer.Contracts.Ports;

/// <summary>
/// Offer-owned gift capability/eligibility and availability read contract. Sale and gift are
/// independent facts on the same Offer identity; a gift-only Offer needs no sale price.
/// Unknown identities or missing authoritative facts fail closed (not eligible / not available).
/// </summary>
public interface IOfferGiftEligibilityLookup
{
    /// <summary>Gift eligibility fact for one Offer identity; never throws for unknown identities.</summary>
    Task<OfferGiftEligibilityFact> GetOfferGiftEligibilityAsync(
        Guid offerId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Batch gift eligibility facts keyed by Offer id; every requested id has a fact,
    /// including fail-closed facts for unknown identities.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, OfferGiftEligibilityFact>> GetOfferGiftEligibilityBatchAsync(
        IReadOnlyCollection<Guid> offerIds,
        CancellationToken cancellationToken);

    /// <summary>Authoritative gift availability fact for one Offer identity.</summary>
    Task<OfferGiftAvailabilityFact> GetOfferGiftAvailabilityAsync(
        Guid offerId,
        CancellationToken cancellationToken);
}
