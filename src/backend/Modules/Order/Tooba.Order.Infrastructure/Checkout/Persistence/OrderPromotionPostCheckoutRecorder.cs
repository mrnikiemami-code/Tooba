using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tooba.BuildingBlocks;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Domain.Enums;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Order.Infrastructure.Events;
using Tooba.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Only the V2 owning finalization use case may call this internal service in its existing
/// primary transaction, after saving its verified economic snapshot and before committing its
/// irreversible checkout-wide decision. The persisted decision IS the Order lifecycle event.
/// Never call from legacy PaymentInbox/status observers or from a request DTO. A null result
/// requires the owner to abort its transaction. No Promotion call here.</summary>
internal sealed partial class OrderPromotionPostCheckoutRecorder(OrderDbContext db, IDatabaseConnectionResolver database,
    ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores, IIntegrationEventSerializer events)
{
    internal async Task<OrderPromotionPostCheckoutFact?> RecordAsync(OrderPromotionReserveLookup key,
        OrderPromotionTerminalOperation operation, OrderPromotionTerminalReason reason, Guid? orderId,
        string verifiedAcceptedFingerprint, IReadOnlyCollection<Guid> completeSellerOrderIds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var tx = db.Database.CurrentTransaction; var context = commerce.Current; var store = stores.Current;
        bool Current() => System.Transactions.Transaction.Current is null && tx is not null
            && ReferenceEquals(tx, db.Database.CurrentTransaction) && tx.GetDbTransaction().IsolationLevel == IsolationLevel.ReadCommitted
            && context is not null && store is not null && ReferenceEquals(context, commerce.Current)
            && ReferenceEquals(store, stores.Current) && db.Database.IsNpgsql()
            && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);
        if (!Current() || !OrderPromotionPostCheckoutQuery.Valid(key)
            || !OrderPromotionPostCheckoutEvidence.ValidDecision(operation, reason, orderId)
            || verifiedAcceptedFingerprint is not { Length: > 0 and <= 256 }
            || OrderPromotionPostCheckoutEvidence.SellerFingerprint(completeSellerOrderIds) is not { } requestedSet) return null;
        await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '2s'", token);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", token);
        // Lock the exact original intent before selecting the whole checkout. It is the same
        // row used by the existing vetoes, not a second distributed or promotion lock.
        var row = await OrderPromotionPostCheckoutQuery.ByKey(db, key, store!.MerchandisingStoreId, true)
            .SingleOrDefaultAsync(token);
        if (!Current() || row is null || row.Status != "Reserved" || row.PromotionLifecycleFencedAt is null
            || row.PromotionCheckoutCreatedAt is not DateTimeOffset created || row.PromotionExpiryBarrierAt is not null
            || row.PromotionCancelledAt is not null || row.AcceptedPlanFingerprint != verifiedAcceptedFingerprint
            || AcceptedPromotionIntentMaterialCodec.Decode(row) is not { } material
            || !OrderPromotionIntentScopeAuthority.Matches(material.Scope, context, store)
            || AcceptedPromotionIntentMaterialCodec.ReadOriginalReservedReceipt(row, material) is not { ClaimVersion: 1, ExpiresAt: DateTimeOffset expiry }) return null;

        var decision = new OrderPromotionPostCheckoutMaterial(operation, reason, verifiedAcceptedFingerprint, requestedSet);
        if (row.PromotionPostCheckoutOperationId is not null)
        {
            var previous = OrderPromotionPostCheckoutEvidence.Read(row);
            return Current() && previous is not null && previous.Material == decision && previous.OrderId == orderId
                && (previous.Receipt is not null || await EnsureOutboxAsync(previous, context!, token)) && Current() ? previous : null;
        }
        // Validate the ACTUAL checkout, not merely a historical creation timestamp.
        if (!await db.Checkouts.AsNoTracking().AnyAsync(x => x.CheckoutId == key.CheckoutId
            && x.CartId == key.CartId && x.PlacedByUserId == row.ActorUserId && x.BuyerPartyId == row.CustomerId, token)) return null;
        var actual = await db.SellerOrders.AsNoTracking().Where(x => x.CheckoutId == key.CheckoutId)
            .Select(x => new { x.SellerOrderId, x.Status }).Take(OrderPromotionPostCheckoutEvidence.MaximumOrders + 1).ToArrayAsync(token);
        var actualIds = actual.Select(x => x.SellerOrderId).ToArray();
        if (!Current() || OrderPromotionPostCheckoutEvidence.SellerFingerprint(actualIds) != requestedSet
            || orderId.HasValue && !actualIds.Contains(orderId.Value)
            || operation == OrderPromotionTerminalOperation.Release && actual.Any(x => x.Status != SellerOrderStatus.Cancelled)
            || operation == OrderPromotionTerminalOperation.Commit && actual.Any(x => x.Status == SellerOrderStatus.Cancelled)) return null;
        var now = await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
            """).SingleOrDefaultAsync(token);
        if (!Current() || now == default || now < created
            || operation == OrderPromotionTerminalOperation.Commit && now >= expiry) return null;
        var eventId = Guid.NewGuid(); var operationId = Guid.NewGuid();
        var body = OrderPromotionPostCheckoutEvidence.Encode(decision);
        var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "order".accepted_promotion_intents SET promotion_post_checkout_operation_id={operationId},
                promotion_post_checkout_event_id={eventId}, promotion_post_checkout_order_id={orderId},
                promotion_post_checkout_at={now}, promotion_post_checkout_decision_json=CAST({body} AS jsonb)
            WHERE intent_id={key.IntentId} AND promotion_post_checkout_operation_id IS NULL
                AND status='Reserved' AND NOT pg_is_in_recovery()
            """, token);
        if (changed != 1 || !Current()) return null;
        var stored = await OrderPromotionPostCheckoutQuery.ByKey(db, key, store.MerchandisingStoreId, true).SingleOrDefaultAsync(token);
        var result = stored is null ? null : OrderPromotionPostCheckoutEvidence.Read(stored);
        return Current() && result is not null && result.OperationId == operationId && result.EventId == eventId
            && result.Material == decision && result.OrderId == orderId
            && await EnsureOutboxAsync(result, context!, token) && Current() ? result : null;
    }

    // Same primary Order transaction as the irreversible decision. The outbox event ID
    // is the exact Order decision event, not a generated delivery or payment inbox ID.
    private async Task<bool> EnsureOutboxAsync(OrderPromotionPostCheckoutFact fact, CommerceContext context, CancellationToken token, bool compensation = false)
    {
        var eventId = compensation ? fact.Compensation!.EventId : fact.EventId;
        var occurredAt = compensation ? fact.Compensation!.At : fact.DecidedAt;
        var metadata = new EventMetadata(eventId, occurredAt, OrderPromotionPostCheckoutIntegrationEvent.EventTypeName,
            null, 1, fact.Scope.TenantId, fact.Scope.DeploymentId, context.Edition.Edition);
        var evt = new OrderPromotionPostCheckoutIntegrationEvent
        {
            Metadata = metadata, ReserveOperationId = fact.Key.OperationId, IntentId = fact.Key.IntentId,
            ClaimId = fact.Key.ClaimId, CheckoutId = fact.Key.CheckoutId, CartId = fact.Key.CartId,
            TerminalOperationId = fact.OperationId, OrderDecisionEventId = compensation ? fact.EventId : null
        };
        var payload = events.SerializePayload(evt);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "order".outbox_messages (id,occurred_at,event_type,payload,version,tenant_id,deployment_id,edition,attempt_count)
            VALUES ({eventId},{occurredAt},{metadata.EventType},{payload},1,{fact.Scope.TenantId},
                {fact.Scope.DeploymentId},{fact.Scope.Edition},0) ON CONFLICT (id) DO NOTHING
            """, token);
        return await db.OutboxMessages.AsNoTracking().AnyAsync(x => x.Id == eventId && x.EventType == metadata.EventType
            && x.Payload == payload && x.Version == 1 && x.TenantId == fact.Scope.TenantId
            && x.DeploymentId == fact.Scope.DeploymentId && x.Edition == fact.Scope.Edition, token);
    }
}

internal static class OrderPromotionPostCheckoutQuery
{
    internal static bool Valid(OrderPromotionReserveLookup? key) => key is not null && key.OperationId != Guid.Empty
        && key.IntentId != Guid.Empty && key.ClaimId != Guid.Empty && key.CheckoutId != Guid.Empty && key.CartId != Guid.Empty;

    internal static IQueryable<AcceptedPromotionIntent> ByKey(OrderDbContext db, OrderPromotionReserveLookup key, Guid? storeId, bool forUpdate)
    {
        FormattableString sql = forUpdate ? (FormattableString)$"""
            SELECT * FROM "order".accepted_promotion_intents WHERE intent_id={key.IntentId} AND operation_id={key.OperationId}
                AND claim_id={key.ClaimId} AND checkout_id={key.CheckoutId} AND cart_id={key.CartId}
                AND store_id={storeId} AND NOT pg_is_in_recovery() FOR UPDATE
            """ : (FormattableString)$"""
            SELECT * FROM "order".accepted_promotion_intents WHERE intent_id={key.IntentId} AND operation_id={key.OperationId}
                AND claim_id={key.ClaimId} AND checkout_id={key.CheckoutId} AND cart_id={key.CartId}
                AND store_id={storeId} AND NOT pg_is_in_recovery()
            """;
        return db.AcceptedPromotionIntents.FromSqlInterpolated(sql).AsNoTracking();
    }
}
