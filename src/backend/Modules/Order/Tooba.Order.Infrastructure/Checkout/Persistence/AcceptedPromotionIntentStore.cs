using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Persistence;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>EF persistence for Order-owned accepted Promotion intent and exact receipt recovery.</summary>
public sealed class AcceptedPromotionIntentStore(OrderDbContext db, ICurrentCommerceContext? commerce = null,
    ICurrentAuthenticatedUser? user = null, IDatabaseConnectionResolver? database = null,
    ICurrentStoreCommerceContext? stores = null) : IAcceptedPromotionIntentStore
{
    private bool Independent(Guid? actor) => System.Transactions.Transaction.Current is null
        && actor is Guid id && id != Guid.Empty && commerce?.Current is not null && database is not null
        && stores?.Current?.MerchandisingStoreId is Guid storeId && storeId != Guid.Empty
        && user is { IsAuthenticated: true } && user.UserId == id
        && db.Database.IsNpgsql() && db.Database.CurrentTransaction is null && !db.ChangeTracker.Entries().Any()
        && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database),
            StringComparison.Ordinal);

    private bool OwnsScope(OrderPromotionAcceptedMaterial material) =>
        OrderPromotionIntentScopeAuthority.Matches(material.Scope, commerce?.Current, stores?.Current);

    /// <inheritdoc />
    public async Task<AcceptedPromotionIntent?> ReadOwnedAsync(OrderPromotionReserveLookup key, Guid actorId, CancellationToken token)
    {
        if (!Independent(actorId) || actorId == Guid.Empty || key is null || key.OperationId == Guid.Empty
            || key.IntentId == Guid.Empty || key.ClaimId == Guid.Empty || key.CheckoutId == Guid.Empty || key.CartId == Guid.Empty)
            return null;
        var context = commerce!.Current;
        var store = stores!.Current;
        var record = await db.AcceptedPromotionIntents.FromSqlInterpolated($"""
            SELECT * FROM "order".accepted_promotion_intents
            WHERE operation_id = {key.OperationId} AND actor_user_id = {actorId}
                AND store_id = {store!.MerchandisingStoreId}
                AND intent_id = {key.IntentId} AND claim_id = {key.ClaimId}
                AND checkout_id = {key.CheckoutId} AND cart_id = {key.CartId} AND NOT pg_is_in_recovery()
            """).AsNoTracking().SingleOrDefaultAsync(token);
        return Independent(actorId) && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && record is not null && AcceptedPromotionIntentMaterialCodec.Decode(record) is { } material
            && OwnsScope(material) ? record : null;
    }

    /// <inheritdoc />
    public async Task<bool> TryInsertAcceptedAsync(AcceptedPromotionIntent intent, CancellationToken token)
    {
        if (!Independent(intent?.ActorUserId) || intent is null || intent.Status != "Accepted" || intent.AcceptedAt != intent.UpdatedAt
            || AcceptedPromotionIntentMaterialCodec.Decode(intent) is not { } material || !OwnsScope(material)) return false;
        // Atomic only in Order's own database. A conflicting key is recovered by the exact
        // scoped operation read, never by minting a replacement identity or reading a foreign owner.
        await using var transaction = await db.Database.BeginTransactionAsync(token);
        // Shared with the explicit V2 Order materializer. A negative checkout's proved absence
        // and actual creation cannot race a new S14 intent on the same original cart.
        var cartLock = $"order.promotion-checkout.cart:{intent.CartId:N}";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT pg_advisory_xact_lock(hashtextextended({cartLock}, 0))
            """, token);
        int count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "order".accepted_promotion_intents
                (intent_id,operation_id,claim_id,checkout_id,cart_id,cart_version,intent_schema_version,
                 customer_id,actor_user_id,store_id,commerce_scope,accepted_plan_fingerprint,policy_version,
                 accepted_selections_json,status,accepted_at,updated_at)
            SELECT {intent.IntentId},{intent.OperationId},{intent.ClaimId},{intent.CheckoutId},{intent.CartId},
                {intent.CartVersion},{intent.IntentSchemaVersion},{intent.CustomerId},{intent.ActorUserId},
                {intent.StoreId},{intent.CommerceScope},{intent.AcceptedPlanFingerprint},{intent.PolicyVersion},
                CAST({intent.AcceptedSelectionsJson} AS jsonb),'Accepted',{intent.AcceptedAt},{intent.UpdatedAt}
            WHERE NOT pg_is_in_recovery() AND NOT EXISTS (
                SELECT 1 FROM "order".checkouts WHERE cart_id={intent.CartId} OR checkout_id={intent.CheckoutId})
            ON CONFLICT DO NOTHING
            """, token);
        await transaction.CommitAsync(token);
        return count == 1;
    }

    /// <inheritdoc />
    public async Task<bool> TryTransitionAsync(AcceptedPromotionIntent next, string expectedStatus,
        DateTimeOffset expectedUpdatedAt, CancellationToken token)
    {
        if (!Independent(next?.ActorUserId) || next is null || next.UpdatedAt < expectedUpdatedAt
            || AcceptedPromotionIntentMaterialCodec.Decode(next) is not { } material || !OwnsScope(material)
            || ((next.Status is "Reserved" or "Rejected")
                && AcceptedPromotionIntentMaterialCodec.ReadFinalReserveReceipt(next, material) is null)
            || (next.Status == "CompensationPending"
                && AcceptedPromotionIntentMaterialCodec.ReadOriginalReservedReceipt(next, material) is null)
            || (expectedStatus, next.Status) is not (("Accepted", "ReservePending") or ("ReservePending", "Reserved")
                or ("ReservePending", "Rejected") or ("Reserved", "CompensationPending"))) return false;
        // Atomic compare-and-set protects a concurrent exact-operation recovery. No owner call
        // or Promotion transaction is performed while this Order row is locked.
        int count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "order".accepted_promotion_intents
            SET status={next.Status}, updated_at={next.UpdatedAt},
                promotion_reserve_receipt_json=CAST({next.PromotionReserveReceiptJson} AS jsonb),
                last_failure_code={next.LastFailureCode}
            WHERE operation_id={next.OperationId} AND intent_id={next.IntentId}
                AND claim_id={next.ClaimId} AND checkout_id={next.CheckoutId} AND cart_id={next.CartId}
                AND actor_user_id={next.ActorUserId} AND customer_id={next.CustomerId} AND store_id={next.StoreId}
                AND commerce_scope={next.CommerceScope} AND status={expectedStatus} AND updated_at={expectedUpdatedAt}
                AND promotion_post_checkout_operation_id IS NULL
                AND cart_version={next.CartVersion} AND intent_schema_version={next.IntentSchemaVersion}
                AND accepted_plan_fingerprint={next.AcceptedPlanFingerprint} AND policy_version={next.PolicyVersion}
                AND accepted_selections_json=CAST({next.AcceptedSelectionsJson} AS jsonb) AND accepted_at={next.AcceptedAt}
                AND ({expectedStatus} <> 'Reserved' OR promotion_reserve_receipt_json=CAST({next.PromotionReserveReceiptJson} AS jsonb))
                AND NOT pg_is_in_recovery()
            """, token);
        return count == 1;
    }
}
