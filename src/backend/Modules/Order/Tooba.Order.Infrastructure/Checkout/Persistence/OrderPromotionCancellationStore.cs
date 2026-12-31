using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Serializes the explicit cancellation, checkout creation and expiry on the exact intent row.
/// The irreversible decision and operation/event IDs commit BEFORE calling Promotion.</summary>
internal sealed class OrderPromotionCancellationStore(DbContextOptions<OrderDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user) : IOrderPromotionCancellationStore
{
    public Task<OrderPromotionCancellationDecision?> BeginAsync(OrderPromotionReserveLookup key, CancellationToken token) =>
        ExecuteAsync(key, null, null, token);

    public Task<OrderPromotionCancellationDecision?> CompleteAsync(OrderPromotionCancellationDecision expected,
        OrderPromotionReleasedReceipt receipt, CancellationToken token) =>
        expected is not null && expected.Receipt is null && expected.Matches(receipt)
            ? ExecuteAsync(expected.Key, expected, receipt, token)
            : Task.FromResult<OrderPromotionCancellationDecision?>(null);

    private async Task<OrderPromotionCancellationDecision?> ExecuteAsync(OrderPromotionReserveLookup key,
        OrderPromotionCancellationDecision? expected, OrderPromotionReleasedReceipt? receipt, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current; var store = stores.Current; var actor = user.UserId;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null && store is not null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && user.IsAuthenticated && actor is Guid id && id != Guid.Empty && user.UserId == actor;
        if (!Current() || key is null || key.OperationId == Guid.Empty || key.IntentId == Guid.Empty || key.ClaimId == Guid.Empty
            || key.CheckoutId == Guid.Empty || key.CartId == Guid.Empty) return null;
        await using var db = new OrderDbContext(options);
        if (!db.Database.IsNpgsql() || !string.Equals(db.Database.GetConnectionString(),
            ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal)) return null;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '2s'", token);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", token);
        Task<AcceptedPromotionIntent?> ReadRowAsync() => db.AcceptedPromotionIntents.FromSqlInterpolated($"""
            SELECT * FROM "order".accepted_promotion_intents WHERE intent_id={key.IntentId} AND operation_id={key.OperationId}
                AND claim_id={key.ClaimId} AND checkout_id={key.CheckoutId} AND cart_id={key.CartId}
                AND actor_user_id={actor!.Value} AND NOT pg_is_in_recovery() FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(token);
        var row = await ReadRowAsync();
        if (!Current() || row is null || row.PromotionLifecycleFencedAt is null || row.PromotionCheckoutCreatedAt is not null
            || row.PromotionExpiryBarrierAt is not null || AcceptedPromotionIntentMaterialCodec.Decode(row) is not { } material
            || !OrderPromotionIntentScopeAuthority.Matches(material.Scope, context, store)
            || AcceptedPromotionIntentMaterialCodec.ReadOriginalReservedReceipt(row, material) is not { ClaimVersion: 1 })
            return null;
        if (await db.Checkouts.AsNoTracking().AnyAsync(x => x.CheckoutId == key.CheckoutId, token)) return null;
        var decision = OrderPromotionCancellationEvidence.Read(row);
        if (expected is null && decision is not null)
        {
            if (!Current()) return null;
            await tx.CommitAsync(token);
            return Current() ? decision : null;
        }
        if (expected is not null)
        {
            if (decision is null || (decision with { Receipt = null }) != expected || !decision.Matches(receipt)) return null;
            if (decision.Receipt is not null)
            {
                if (decision.Receipt != receipt || !Current()) return null;
                await tx.CommitAsync(token);
                return Current() ? decision : null;
            }
        }
        var now = await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
            """).SingleOrDefaultAsync(token);
        if (!Current() || now == default || now < row.UpdatedAt || now < row.PromotionLifecycleFencedAt.Value) return null;
        int affected;
        if (expected is null)
        {
            if (row.Status is not ("Reserved" or "CompensationPending") || row.PromotionCancelledAt is not null
                || row.PromotionCancelEventId is not null || row.PromotionCancelOperationId is not null) return null;
            var operation = Guid.NewGuid(); var evt = Guid.NewGuid();
            affected = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "order".accepted_promotion_intents SET status='CompensationPending',
                    last_failure_code='order.promotion_intent.cancelled_by_buyer', updated_at={now},
                    promotion_cancel_operation_id={operation}, promotion_cancel_event_id={evt}, promotion_cancelled_at={now}
                WHERE intent_id={key.IntentId} AND promotion_cancelled_at IS NULL AND promotion_expiry_barrier_at IS NULL
                    AND promotion_checkout_created_at IS NULL AND status IN ('Reserved','CompensationPending')
                """, token);
        }
        else
        {
            var serialized = OrderPromotionCancellationEvidence.Encode(receipt!);
            affected = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "order".accepted_promotion_intents SET status='Released', updated_at={now},
                    promotion_release_receipt_json=CAST({serialized} AS jsonb)
                WHERE intent_id={key.IntentId} AND status='CompensationPending'
                    AND promotion_cancel_operation_id={expected.ReleaseOperationId}
                    AND promotion_cancel_event_id={expected.CancellationEventId} AND promotion_release_receipt_json IS NULL
                """, token);
        }
        if (affected != 1 || !Current()) return null;
        var persisted = await ReadRowAsync();
        var result = persisted is null ? null : OrderPromotionCancellationEvidence.Read(persisted);
        if (result is null || result.Key != key || result.Scope != material.Scope || result.ActorUserId != actor
            || expected is not null && ((result with { Receipt = null }) != expected || result.Receipt != receipt)
            || !Current()) return null;
        await tx.CommitAsync(token);
        return Current() ? result : null;
    }
}
