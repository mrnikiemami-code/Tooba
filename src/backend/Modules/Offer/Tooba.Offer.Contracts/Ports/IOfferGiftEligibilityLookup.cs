using Tooba.Offer.Contracts.Dtos;

namespace Tooba.Offer.Contracts.Ports;

/// <summary>
/// Offer-owned gift capability/eligibility and availability read contract. Sale and gift are
/// independent facts on the same Offer identity; a gift-only Offer needs no sale price.
/// Unknown identities or missing authoritative facts fail closed (not eligible / not available).
/// </summary>
public interface IOfferGiftEligibilityLookup
{
    /// <summary>One owner read of Offer identity and capability. Null means an older implementation lacks this contract;
    /// an empty map means no matching facts, never permission to substitute.</summary>
    Task<IReadOnlyDictionary<Guid, OfferIdentityCapabilityFact>?> GetOfferFactsBatchAsync(
        IReadOnlyCollection<Guid> offerIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, OfferIdentityCapabilityFact>?>(null);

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

/// <summary>Both facts originate from the same owning persisted Offer row.</summary>
public sealed record OfferIdentityCapabilityFact(OfferReference Identity, OfferGiftEligibilityFact Capability);
