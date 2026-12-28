using Tooba.Offer.Contracts.Dtos;
using Tooba.BuildingBlocks;

namespace Tooba.Offer.Contracts.Ports;

/// <summary>
/// Offer-owned read contract for immutable versioned bundle composition and availability facts.
/// Promotion consumes this contract; it never reads Promotion persistence or redefines components.
/// Unsupported modes (choose-N) stay referenceable but not publishable/executable.
/// </summary>
public interface IOfferBundleLookup
{
    /// <summary>
    /// Resolves one immutable bundle revision. Returns null when the definition does not exist;
    /// a defined but gated mode is returned with <see cref="BundleDefinitionReference.IsPublishable"/>
    /// false and its blocking gate code.
    /// </summary>
    Task<BundleDefinitionReference?> FindBundleAsync(
        Guid bundleId,
        long bundleRevision,
        CancellationToken cancellationToken);

    /// <summary>
    /// Batch-resolves bundle revisions; missing identities are omitted from the result map.
    /// </summary>
    Task<IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference>> FindBundlesBatchAsync(
        IReadOnlyCollection<BundleRevisionKey> keys,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reads sale readiness for 1–60 distinct exact revisions and one authorized seller/currency/channel.
    /// Invalid requests return no facts; unavailable legacy implementations fail closed.
    /// This is not a price quote or authorization to publish.
    /// </summary>
    Task<IReadOnlyDictionary<BundleRevisionKey, BundleSaleReadinessFact>> GetSaleReadinessBatchAsync(
        BundleSaleReadinessRequest request, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<BundleRevisionKey, BundleSaleReadinessFact>>(
            new Dictionary<BundleRevisionKey, BundleSaleReadinessFact>());

    /// <summary>
    /// Resolves 1–60 exact owner-bound definitions and component sale facts in one logical batch.
    /// Implementations without owner proof must fail closed; never loop over individual sellers.
    /// </summary>
    Task<IReadOnlyDictionary<BundleRevisionKey, BundleSaleProof>> GetSaleProofBatchAsync(
        BundleSaleProofRequest request, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<BundleRevisionKey, BundleSaleProof>>(
            new Dictionary<BundleRevisionKey, BundleSaleProof>());

    /// <summary>Open an isolated read session for one authorized commerce evaluation.
    /// Owners without this capability return null; no global or cross-request cache.</summary>
    IBundleOwnerReadSession? OpenRewardReadSession(SalesChannel channel) => null;

    /// <summary>
    /// Authoritative availability fact for a fixed all-of bundle revision. Missing or gated
    /// definitions return null; unavailable stock returns a non-available fact with a reason code.
    /// </summary>
    Task<BundleAvailabilityFact?> GetBundleAvailabilityAsync(
        Guid bundleId,
        long bundleRevision,
        CancellationToken cancellationToken);
}

/// <summary>Opaque request-local owner facts, resolved by the owner rather than supplied
/// by the consumer. Exact revision/owner/channel validation remains mandatory on use.</summary>
public interface IBundleOwnerReadSession
{
    /// <summary>Resolves immutable bundle definitions for the requested revisions; missing keys are omitted.</summary>
    Task<IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference>> ReadDefinitionsAsync(
        IReadOnlyCollection<BundleRevisionKey> keys, CancellationToken token);
    /// <summary>Reads owner identity and capability facts for the requested offers.</summary>
    Task<IReadOnlyDictionary<Guid, OfferIdentityCapabilityFact>> ReadOfferFactsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken token);
    /// <summary>Reads stocked component proofs for the requested offers.</summary>
    Task<IReadOnlyDictionary<Guid, BundleSaleComponentProof>> ReadStockedComponentsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken token);
    /// <summary>Reads owner sale proofs for the requested bundle revisions in one currency.</summary>
    Task<IReadOnlyDictionary<BundleRevisionKey, BundleSaleProof>> ReadSaleProofsAsync(
        IReadOnlyCollection<BundleRevisionKey> keys, string currency, CancellationToken token);
}
