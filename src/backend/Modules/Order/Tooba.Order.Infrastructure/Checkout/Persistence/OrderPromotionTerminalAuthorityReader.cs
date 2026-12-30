using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Order-owned terminal authority for the durable expiry barrier and an explicit
/// pre-checkout cancellation, and exact persisted post-creation decision. No legacy finality inference.</summary>
internal sealed partial class OrderPromotionTerminalAuthorityReader(DbContextOptions<OrderDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, IClock clock, IEnumerable<IOrderPromotionExpiryWorkerAuthority> workers,
    OrderPromotionPostCheckoutDispatchLease postCheckout)
    : IOrderPromotionTerminalAuthorityReader
{
    public async Task<OrderPromotionTerminalAuthority?> ReadAsync(OrderPromotionTerminalLookup key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (user.IsAuthenticated)
            return await ReadCancellationAsync(key, token) ?? await ReadPostCheckoutAsync(key, token);
        if (postCheckout.Current is not null) return await ReadPostCheckoutAsync(key, token);
        var context = commerce.Current; var store = stores.Current;
        var readers = workers.Take(2).ToArray();
        if (readers.Length != 1 || key is null || key.OperationId == Guid.Empty
            || key.CheckoutId == Guid.Empty || key.ClaimId is not Guid claim || claim == Guid.Empty
            || key.IntentId is not Guid intent || intent == Guid.Empty || key.CartId is not Guid cart || cart == Guid.Empty)
            return null;
        var worker = readers[0];
        var proof = worker.Read(key);
        bool Current() => System.Transactions.Transaction.Current is null && !user.IsAuthenticated && user.UserId is null
            && context is not null && store is not null && ReferenceEquals(context, commerce.Current)
            && ReferenceEquals(store, stores.Current) && proof is not null && worker.Read(key) == proof
            && OrderPromotionIntentScopeAuthority.Matches(proof.Scope, context, store);
        if (!Current() || proof is null || proof.Lookup != key || proof.ActorUserId == Guid.Empty
            || proof.CustomerId == Guid.Empty || proof.ClaimVersion != 1) return null;
        try
        {
            await using var db = new OrderDbContext(options);
            if (!db.Database.IsNpgsql() || !string.Equals(db.Database.GetConnectionString(),
                ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal)) return null;
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '2s'", token);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", token);
            // Same unique intent row as the checkout insertion trigger. The original
            // immutable reserve receipt is validated, not a caller-provided expiry.
            var row = await db.AcceptedPromotionIntents.FromSqlInterpolated($"""
                SELECT * FROM "order".accepted_promotion_intents WHERE intent_id={intent} AND claim_id={claim}
                  AND checkout_id={key.CheckoutId} AND cart_id={cart} AND actor_user_id={proof.ActorUserId}
                  AND customer_id={proof.CustomerId} AND store_id={proof.Scope.StoreId} AND NOT pg_is_in_recovery()
                FOR UPDATE
                """).AsNoTracking().SingleOrDefaultAsync(token);
            if (!Current() || row is null || row.PromotionLifecycleFencedAt is null
                || row.PromotionCheckoutCreatedAt is not null || AcceptedPromotionIntentMaterialCodec.Decode(row) is not { } material
                || material.Scope != proof.Scope || AcceptedPromotionIntentMaterialCodec.ReadOriginalReservedReceipt(row, material)
                    is not { ClaimVersion: 1, ExpiresAt: DateTimeOffset expiry } || expiry != proof.ClaimExpiresAt)
                return null;
            var now = await db.Database.SqlQuery<DateTimeOffset>($"""
                SELECT clock_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
                """).SingleOrDefaultAsync(token);
            if (now == default || now < expiry || !Current()) return null;
            // With the intent row locked, a competing checkout insert either committed
            // already (deny), or is blocked until our veto is durable. No cross-module locks.
            if (await db.Checkouts.AsNoTracking().AnyAsync(x => x.CheckoutId == key.CheckoutId, token)) return null;
            var barrier = row.PromotionExpiryBarrierAt;
            if (barrier is null)
            {
                if (row.Status != "Reserved") return null;
                var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE "order".accepted_promotion_intents SET promotion_expiry_barrier_at={now}
                    WHERE intent_id={intent} AND claim_id={claim} AND status='Reserved'
                      AND promotion_expiry_barrier_at IS NULL AND NOT pg_is_in_recovery()
                    """, token);
                if (changed != 1 || !Current()) return null;
                barrier = now;
            }
            if (barrier.Value < expiry || barrier.Value > now || !Current()) return null;
            await tx.CommitAsync(token);
            if (!Current()) return null;
            var observation = clock.UtcNow.ToUniversalTime();
            var lease = new DateTimeOffset(observation.UtcTicks - observation.UtcTicks % 10, TimeSpan.Zero);
            var reference = FormattableString.Invariant($"order:promotion-expiry:{intent:N}:{claim:N}:{barrier.Value.UtcTicks}");
            return new(OrderPromotionTerminalOperation.Expire, proof.Scope, key.OperationId, claim,
                key.CheckoutId, intent, cart, proof.ActorUserId, proof.CustomerId, proof.ClaimVersion, expiry,
                null, null, OrderPromotionTerminalReason.Unspecified, reference, reference, lease, lease.AddSeconds(30), false);
        }
        catch (Exception) { token.ThrowIfCancellationRequested(); return null; }
    }
}
