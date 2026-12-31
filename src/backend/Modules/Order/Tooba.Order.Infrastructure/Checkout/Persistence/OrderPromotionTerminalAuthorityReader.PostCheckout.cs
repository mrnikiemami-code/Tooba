using Microsoft.EntityFrameworkCore;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Persistence;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

internal sealed partial class OrderPromotionTerminalAuthorityReader
{
    private async Task<OrderPromotionTerminalAuthority?> ReadPostCheckoutAsync(OrderPromotionTerminalLookup key, CancellationToken token)
    {
        var context = commerce.Current; var store = stores.Current; var actor = user.UserId;
        var authenticated = user.IsAuthenticated; var capability = postCheckout.Current;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null && store is not null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && user.IsAuthenticated == authenticated && user.UserId == actor
            && (authenticated ? actor.HasValue && actor.Value != Guid.Empty
                : actor is null && capability is not null && ReferenceEquals(capability, postCheckout.Current));
        if (!Current() || key is null || key.OperationId == Guid.Empty || key.CheckoutId == Guid.Empty
            || key.ClaimId == Guid.Empty || key.IntentId == Guid.Empty || key.CartId == Guid.Empty) return null;
        if (!authenticated && (capability!.OperationId != key.OperationId || capability.Key.CheckoutId != key.CheckoutId
            || key.ClaimId.HasValue && capability.Key.ClaimId != key.ClaimId
            || key.IntentId.HasValue && capability.Key.IntentId != key.IntentId
            || key.CartId != capability.Key.CartId && key.CartId.HasValue)) return null;
        try
        {
            await using var db = new OrderDbContext(options);
            if (!db.Database.IsNpgsql() || !string.Equals(db.Database.GetConnectionString(),
                ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal)) return null;
            var owner = authenticated ? actor!.Value : capability!.ActorUserId;
            var query = db.AcceptedPromotionIntents.FromSqlInterpolated($"""
                SELECT * FROM "order".accepted_promotion_intents
                WHERE promotion_post_checkout_operation_id={key.OperationId} AND checkout_id={key.CheckoutId}
                    AND actor_user_id={owner} AND store_id={store!.MerchandisingStoreId} AND NOT pg_is_in_recovery()
                """).AsNoTracking();
            if (key.ClaimId.HasValue) query = query.Where(x => x.ClaimId == key.ClaimId);
            if (key.IntentId.HasValue) query = query.Where(x => x.IntentId == key.IntentId);
            if (key.CartId.HasValue) query = query.Where(x => x.CartId == key.CartId);
            var row = await query.SingleOrDefaultAsync(token);
            if (!Current() || row is null || OrderPromotionPostCheckoutEvidence.Read(row) is not { } fact
                || !OrderPromotionIntentScopeAuthority.Matches(fact.Scope, context, store)
                || !authenticated && (fact with { Receipt = null }) != capability) return null;
            var observed = clock.UtcNow.ToUniversalTime();
            var now = new DateTimeOffset(observed.UtcTicks - observed.UtcTicks % 10, TimeSpan.Zero);
            var reference = FormattableString.Invariant($"order:promotion-terminal:{fact.Key.IntentId:N}:{fact.EventId:N}:{fact.DecidedAt.UtcTicks}");
            // Post-creation expiry needs the immutable real owner compensation event;
            // the deferred primary constraint proves that all seller orders were cancelled.
            var barrier = fact.Compensation is { } comp
                ? FormattableString.Invariant($"order:promotion-post-compensation:{fact.Key.IntentId:N}:{comp.EventId:N}:{comp.At.UtcTicks}") : null;
            return Current() ? new(fact.Material.Operation, fact.Scope, fact.OperationId, fact.Key.ClaimId,
                fact.Key.CheckoutId, fact.Key.IntentId, fact.Key.CartId, fact.ActorUserId, fact.CustomerId, 1,
                fact.ClaimExpiresAt, fact.OrderId, fact.EventId, fact.Material.Reason, reference, barrier,
                now, now.AddSeconds(30), fact.Receipt is not null) : null;
        }
        catch (Exception) { token.ThrowIfCancellationRequested(); return null; }
    }
}
