using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Persistence;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Persistence;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>EF persistence for Order-owned accepted Promotion intent and exact receipt recovery.</summary>
public sealed class AcceptedPromotionIntentStore(OrderDbContext db, ICurrentCommerceContext? commerce = null,
    ICurrentAuthenticatedUser? user = null, IDatabaseConnectionResolver? database = null) : IAcceptedPromotionIntentStore
{
    public Task<AcceptedPromotionIntent?> FindByOperationIdAsync(Guid operationId, CancellationToken token)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("Operation id is required.", nameof(operationId));
        return db.AcceptedPromotionIntents.SingleOrDefaultAsync(x => x.OperationId == operationId, token);
    }

    public Task<AcceptedPromotionIntent?> FindByCheckoutIdAsync(Guid checkoutId, CancellationToken token)
    {
        if (checkoutId == Guid.Empty) throw new ArgumentException("Checkout id is required.", nameof(checkoutId));
        return db.AcceptedPromotionIntents.SingleOrDefaultAsync(x => x.CheckoutId == checkoutId, token);
    }

    public async Task AddAndSaveAsync(AcceptedPromotionIntent intent, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(intent);
        db.AcceptedPromotionIntents.Add(intent);
        await db.SaveChangesAsync(token);
    }

    public Task SaveChangesAsync(CancellationToken token) => db.SaveChangesAsync(token);

    private bool Independent(Guid? actor) => System.Transactions.Transaction.Current is null
        && actor is Guid id && id != Guid.Empty && commerce?.Current is not null && database is not null
        && user is { IsAuthenticated: true } && user.UserId == id
        && db.Database.IsNpgsql() && db.Database.CurrentTransaction is null && !db.ChangeTracker.Entries().Any()
        && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database),
            StringComparison.Ordinal);

    private bool OwnsScope(OrderPromotionAcceptedMaterial material)
    {
        var context = commerce?.Current;
        var scope = material.Scope;
        return context is not null && scope.DeploymentId == context.Edition.DeploymentId
            && scope.Edition == context.Edition.Edition.ToString() && scope.TenantId == context.Tenant?.TenantId.Value
            && (context.Edition.Edition switch
            {
                ToobaEdition.Marketplace => context.Tenant is null,
                ToobaEdition.SingleStore => context.Tenant is { Status: TenantStatus.Active } t
                    && t.ConnectionReference == context.DatabaseConnectionReference,
                _ => false
            });
    }

    public async Task<AcceptedPromotionIntent?> ReadOwnedAsync(OrderPromotionReserveLookup key, Guid actorId, CancellationToken token)
    {
        if (!Independent(actorId) || actorId == Guid.Empty || key is null || key.OperationId == Guid.Empty
            || key.IntentId == Guid.Empty || key.ClaimId == Guid.Empty || key.CheckoutId == Guid.Empty || key.CartId == Guid.Empty)
            return null;
        var record = await db.AcceptedPromotionIntents.FromSqlInterpolated($"""
            SELECT * FROM "order".accepted_promotion_intents
            WHERE operation_id = {key.OperationId} AND actor_user_id = {actorId}
                AND intent_id = {key.IntentId} AND claim_id = {key.ClaimId}
                AND checkout_id = {key.CheckoutId} AND cart_id = {key.CartId} AND NOT pg_is_in_recovery()
            """).AsNoTracking().SingleOrDefaultAsync(token);
        return Independent(actorId) && record is not null && AcceptedPromotionIntentMaterialCodec.Decode(record) is { } material
            && OwnsScope(material) ? record : null;
    }

    public async Task<bool> TryInsertAcceptedAsync(AcceptedPromotionIntent intent, CancellationToken token)
    {
        if (!Independent(intent?.ActorUserId) || intent is null || intent.Status != "Accepted" || intent.AcceptedAt != intent.UpdatedAt
            || AcceptedPromotionIntentMaterialCodec.Decode(intent) is not { } material || !OwnsScope(material)) return false;
        // Atomic only in Order's own database. A conflicting key is recovered by the exact
        // scoped operation read, never by minting a replacement identity or reading a foreign owner.
        int count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "order".accepted_promotion_intents
                (intent_id,operation_id,claim_id,checkout_id,cart_id,cart_version,intent_schema_version,
                 customer_id,actor_user_id,store_id,commerce_scope,accepted_plan_fingerprint,policy_version,
                 accepted_selections_json,status,accepted_at,updated_at)
            SELECT {intent.IntentId},{intent.OperationId},{intent.ClaimId},{intent.CheckoutId},{intent.CartId},
                {intent.CartVersion},{intent.IntentSchemaVersion},{intent.CustomerId},{intent.ActorUserId},
                {intent.StoreId},{intent.CommerceScope},{intent.AcceptedPlanFingerprint},{intent.PolicyVersion},
                CAST({intent.AcceptedSelectionsJson} AS jsonb),'Accepted',{intent.AcceptedAt},{intent.UpdatedAt}
            WHERE NOT pg_is_in_recovery()
            ON CONFLICT DO NOTHING
            """, token);
        return count == 1;
    }

    public async Task<bool> TryTransitionAsync(AcceptedPromotionIntent next, string expectedStatus,
        DateTimeOffset expectedUpdatedAt, CancellationToken token)
    {
        if (!Independent(next?.ActorUserId) || next is null || next.UpdatedAt < expectedUpdatedAt
            || AcceptedPromotionIntentMaterialCodec.Decode(next) is not { } material || !OwnsScope(material)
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
                AND NOT pg_is_in_recovery()
            """, token);
        return count == 1;
    }
}
