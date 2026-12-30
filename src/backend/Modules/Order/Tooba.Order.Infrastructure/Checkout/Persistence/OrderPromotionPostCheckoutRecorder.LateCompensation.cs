using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Persistence;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

internal sealed partial class OrderPromotionPostCheckoutRecorder
{
    /// <summary>Internal S16 owner transaction ONLY, after the actual owner has verified external
    /// compensation and irreversible no-finality. Record before cancelling all seller orders
    /// in this SAME transaction; a deferred primary constraint rejects commit unless every
    /// seller order is cancelled and the exact compensation notification exists. The original
    /// Commit identity never changes. A missing/unknown external proof cannot invoke this method.
    /// Return null means abort. This is not a payment refund, status observer, or public capability.</summary>
    internal async Task<OrderPromotionPostCheckoutFact?> RecordLateCompensationAsync(OrderPromotionReserveLookup key,
        OrderPromotionPostCheckoutCompensationProof verifiedOwnerProof, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var tx = db.Database.CurrentTransaction; var context = commerce.Current; var store = stores.Current;
        bool Current() => System.Transactions.Transaction.Current is null && tx is not null
            && ReferenceEquals(tx, db.Database.CurrentTransaction) && tx.GetDbTransaction().IsolationLevel == IsolationLevel.ReadCommitted
            && context is not null && store is not null && ReferenceEquals(context, commerce.Current)
            && ReferenceEquals(store, stores.Current) && db.Database.IsNpgsql()
            && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);
        if (!Current() || !OrderPromotionPostCheckoutQuery.Valid(key) || verifiedOwnerProof is null) return null;
        await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '2s'", token);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", token);
        var row = await OrderPromotionPostCheckoutQuery.ByKey(db, key, store!.MerchandisingStoreId, true).SingleOrDefaultAsync(token);
        if (!Current() || row is null || OrderPromotionPostCheckoutEvidence.Read(row) is not { } decision
            || !OrderPromotionIntentScopeAuthority.Matches(decision.Scope, context, store)
            || OrderPromotionPostCheckoutEvidence.BindCompensation(decision, verifiedOwnerProof) is not { } verifiedOwnerCompensationReference) return null;
        if (decision.Compensation is { } existing)
            return existing.EventId == verifiedOwnerProof.CompensationEventId && existing.OwnerProofReference == verifiedOwnerCompensationReference
                && (decision.Receipt is not null || await EnsureOutboxAsync(decision, context!, token, compensation: true))
                && Current() ? decision : null;
        // A known consumed receipt must go to the separate S16 reversal, not this barrier.
        if (decision.Receipt is not null) return null;
        var now = await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
            """).SingleOrDefaultAsync(token);
        if (!Current() || now == default || now < decision.ClaimExpiresAt || now < decision.DecidedAt) return null;
        var eventId = verifiedOwnerProof.CompensationEventId;
        var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "order".accepted_promotion_intents SET promotion_post_checkout_compensation_event_id={eventId},
                promotion_post_checkout_compensated_at={now}, promotion_post_checkout_compensation_reference={verifiedOwnerCompensationReference}
            WHERE intent_id={key.IntentId} AND promotion_post_checkout_operation_id={decision.OperationId}
                AND promotion_post_checkout_event_id={decision.EventId} AND promotion_post_checkout_compensation_event_id IS NULL
                AND promotion_post_checkout_receipt_json IS NULL AND NOT pg_is_in_recovery()
            """, token);
        if (changed != 1 || !Current()) return null;
        var stored = await OrderPromotionPostCheckoutQuery.ByKey(db, key, store.MerchandisingStoreId, true).SingleOrDefaultAsync(token);
        var result = stored is null ? null : OrderPromotionPostCheckoutEvidence.Read(stored);
        return result is { Compensation: { } comp } && comp.EventId == eventId
            && comp.OwnerProofReference == verifiedOwnerCompensationReference && Current()
            && await EnsureOutboxAsync(result, context!, token, compensation: true) && Current() ? result : null;
    }
}
