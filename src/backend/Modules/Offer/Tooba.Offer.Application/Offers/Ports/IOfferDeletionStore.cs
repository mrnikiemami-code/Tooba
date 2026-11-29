namespace Tooba.Offer.Application.Offers.Ports;

public enum OfferDeletionOutcome
{
    Deleted,
    Replayed,
    NotFound,
    Conflict,
    Protected,
    HistoryUnknown
}

/// <summary>Atomically fences reference claims, verifies owner and revision, removes only a certified unused Offer and retains its receipt.</summary>
public interface IOfferDeletionStore
{
    Task<OfferDeletionOutcome> TryDeleteAsync(Guid offerId, Guid sellerPartyId,
        DateTimeOffset expectedVersion, Guid operationId, Guid actorUserId,
        DateTimeOffset occurredAt, CancellationToken cancellationToken);
}
