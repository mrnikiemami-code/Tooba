using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Persistence;
using Tooba.Offer.Application.Offers.Ports;
using Tooba.Offer.Contracts.Ports;
using Tooba.Offer.Infrastructure.Persistence;

namespace Tooba.Offer.Infrastructure.Adapters;

/// <summary>Offer-owned durable reference admission and deletion transaction. The function uses only the Offer schema.</summary>
internal sealed class OfferDeletionStore(OfferDbContext db, ICurrentCommerceContext commerce,
    IDatabaseConnectionResolver connections) : IOfferDeletionStore, IOfferReferenceProtection
{
    public Task<bool> ProtectAsync(Guid offerId, CancellationToken cancellationToken) =>
        ProtectManyAsync([offerId], cancellationToken);

    public async Task<bool> ProtectManyAsync(IReadOnlyCollection<Guid> offerIds, CancellationToken cancellationToken)
    {
        if (offerIds.Any(id => id == Guid.Empty)) return false;
        var ids = offerIds.Distinct().OrderBy(id => id).ToArray();
        if (ids.Length == 0) return true;
        // Independent autocommit: do not let a participant's or Offer unit-of-work rollback erase a
        // durable admission. The same Offer-owned row is locked by the final deletion function.
        var settings = new NpgsqlConnectionStringBuilder(ToobaNpgsql.ResolveForContext(commerce, connections))
        { Enlist = false };
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            UPDATE offer.reference_fences AS fence
            SET protected_at = COALESCE(protected_at, clock_timestamp())
            WHERE fence.offer_id = ANY(@ids) AND fence.deleted_at IS NULL
              AND EXISTS (SELECT 1 FROM offer.offers AS existing WHERE existing.offer_id = fence.offer_id)
            """, connection);
        command.Parameters.AddWithValue("ids", ids);
        var result = await command.ExecuteNonQueryAsync(cancellationToken);
        return result == ids.Length;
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
