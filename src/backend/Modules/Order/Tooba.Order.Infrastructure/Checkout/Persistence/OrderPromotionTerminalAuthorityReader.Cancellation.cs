using Microsoft.EntityFrameworkCore;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Persistence;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

internal sealed partial class OrderPromotionTerminalAuthorityReader
{
    /// <summary>Independent primary proof of the actual committed buyer cancellation. Indexed
    /// by its server-owned operation; optional identities are exact when supplied by Promotion.</summary>
    private async Task<OrderPromotionTerminalAuthority?> ReadCancellationAsync(OrderPromotionTerminalLookup key,
        CancellationToken token)
    {
        var context = commerce.Current; var store = stores.Current; var actor = user.UserId;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null && store is not null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && user.IsAuthenticated && actor is Guid id && id != Guid.Empty && user.UserId == actor;
        if (!Current() || key is null || key.OperationId == Guid.Empty || key.CheckoutId == Guid.Empty
            || key.ClaimId == Guid.Empty || key.IntentId == Guid.Empty || key.CartId == Guid.Empty) return null;
        try
        {
            await using var db = new OrderDbContext(options);
            if (!db.Database.IsNpgsql() || !string.Equals(db.Database.GetConnectionString(),
                ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal)) return null;
            var query = db.AcceptedPromotionIntents.FromSqlInterpolated($"""
                SELECT * FROM "order".accepted_promotion_intents WHERE promotion_cancel_operation_id={key.OperationId}
                    AND checkout_id={key.CheckoutId} AND actor_user_id={actor!.Value} AND NOT pg_is_in_recovery()
                """).AsNoTracking();
            if (key.ClaimId.HasValue) query = query.Where(x => x.ClaimId == key.ClaimId);
            if (key.IntentId.HasValue) query = query.Where(x => x.IntentId == key.IntentId);
            if (key.CartId.HasValue) query = query.Where(x => x.CartId == key.CartId);
            var row = await query.SingleOrDefaultAsync(token);
            if (!Current() || row is null || OrderPromotionCancellationEvidence.Read(row) is not { } fact
                || !OrderPromotionIntentScopeAuthority.Matches(fact.Scope, context, store)
                || fact.ReleaseOperationId != key.OperationId || fact.Key.CheckoutId != key.CheckoutId) return null;
            var observed = clock.UtcNow.ToUniversalTime();
            var now = new DateTimeOffset(observed.UtcTicks - observed.UtcTicks % 10, TimeSpan.Zero);
            var reference = FormattableString.Invariant($"order:promotion-cancel:{fact.Key.IntentId:N}:{fact.CancellationEventId:N}:{fact.CancelledAt.UtcTicks}");
            return Current() ? new(OrderPromotionTerminalOperation.Release, fact.Scope, fact.ReleaseOperationId,
                fact.Key.ClaimId, fact.Key.CheckoutId, fact.Key.IntentId, fact.Key.CartId, fact.ActorUserId, fact.CustomerId,
                1, fact.ClaimExpiresAt, null, fact.CancellationEventId, OrderPromotionTerminalReason.CheckoutCancelled,
                reference, null, now, now.AddSeconds(30), fact.Receipt is not null) : null;
        }
        catch (Exception) { token.ThrowIfCancellationRequested(); return null; }
    }
}
