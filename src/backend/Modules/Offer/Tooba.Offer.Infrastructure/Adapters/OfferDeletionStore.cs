using Microsoft.EntityFrameworkCore;
using Tooba.Offer.Application.Offers.Ports;
using Tooba.Offer.Contracts.Ports;
using Tooba.Offer.Infrastructure.Persistence;

namespace Tooba.Offer.Infrastructure.Adapters;

/// <summary>Offer-owned durable reference admission and deletion transaction. The function uses only the Offer schema.</summary>
internal sealed class OfferDeletionStore(OfferDbContext db) : IOfferDeletionStore, IOfferReferenceProtection
{
    public async Task<bool> ProtectAsync(Guid offerId, CancellationToken cancellationToken)
    {
        if (offerId == Guid.Empty) return false;
        var result = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE offer.reference_fences AS fence
            SET protected_at = COALESCE(protected_at, clock_timestamp())
            WHERE fence.offer_id = {offerId} AND fence.deleted_at IS NULL
              AND EXISTS (SELECT 1 FROM offer.offers AS existing WHERE existing.offer_id = fence.offer_id)
            """, cancellationToken);
        return result == 1;
    }

    public async Task<OfferDeletionOutcome> TryDeleteAsync(Guid offerId, Guid sellerPartyId,
        DateTimeOffset expectedVersion, Guid operationId, Guid actorUserId, DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var result = await db.Database.SqlQuery<string>($"""
            SELECT offer.try_delete_unused_offer({offerId}, {sellerPartyId}, {expectedVersion.ToUniversalTime()},
                {operationId}, {actorUserId}, {occurredAt.ToUniversalTime()}) AS "Value"
            """).SingleAsync(cancellationToken);
        return result switch
        {
            "deleted" => OfferDeletionOutcome.Deleted,
            "replayed" => OfferDeletionOutcome.Replayed,
            "not_found" => OfferDeletionOutcome.NotFound,
            "conflict" => OfferDeletionOutcome.Conflict,
            "protected" => OfferDeletionOutcome.Protected,
            _ => OfferDeletionOutcome.HistoryUnknown,
        };
    }
}
