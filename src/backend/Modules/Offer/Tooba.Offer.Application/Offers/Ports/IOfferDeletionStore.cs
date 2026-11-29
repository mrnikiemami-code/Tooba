namespace Tooba.Offer.Application.Offers.Ports;

/// <summary>Atomic deletion outcome.</summary>
public enum OfferDeletionOutcome
{
    /// <summary>Physical row removed and receipt retained.</summary>
    Deleted,

    /// <summary>Same operation and revision already applied.</summary>
    Replayed,

    /// <summary>No Offer with that identity and owner.</summary>
    NotFound,

    /// <summary>Stale revision or changed operation.</summary>
    Conflict,

    /// <summary>A durable reference still protects the Offer.</summary>
    Protected,

    /// <summary>Historical absence is not proven (coverage epoch unknown).</summary>
    HistoryUnknown
}

/// <summary>Atomically fences reference claims, verifies owner and revision, removes only a certified unused Offer and retains its receipt.</summary>
public interface IOfferDeletionStore
{
    /// <summary>Atomically fence, verify owner/revision and remove only a certified unused Offer.</summary>
    /// <param name="offerId">Offer identity.</param>
    /// <param name="sellerPartyId">Real Offer owner expected by the fence.</param>
    /// <param name="expectedVersion">Durable updated_at revision.</param>
    /// <param name="operationId">Idempotency operation identity.</param>
    /// <param name="actorUserId">Authenticated actor.</param>
    /// <param name="occurredAt">Server instant for the receipt.</param>
    /// <param name="cancellationToken">Caller token.</param>
    Task<OfferDeletionOutcome> TryDeleteAsync(Guid offerId, Guid sellerPartyId,
        DateTimeOffset expectedVersion, Guid operationId, Guid actorUserId,
        DateTimeOffset occurredAt, CancellationToken cancellationToken);
}
