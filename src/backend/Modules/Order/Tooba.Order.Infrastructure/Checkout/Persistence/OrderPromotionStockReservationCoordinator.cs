using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Inventory.Contracts.Checkout;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Persistence;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

internal sealed record OrderPromotionStockReservationFact(OrderPromotionStockPreparation Original,
    PromotionCheckoutStockResult Stock);

/// <summary>Actual explicit original stock operation. Persist/read exact preparation first,
/// acquire current H0/S14 and Cart owner fences, then invoke real Inventory local transaction.
/// No Order creation here; finalizer rereads original plan and reacquires exact Cart/Inventory
/// fences. Unknown response keeps the same immutable original and never releases by guess.</summary>
internal sealed class OrderPromotionStockReservationCoordinator(OrderDbContext db,
    OrderPromotionStockPreparationStore preparations, IPromotionCheckoutCartTransactionPort cartOwner,
    IPromotionCheckoutStockOwnerPort inventory, ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext stores, ICurrentAuthenticatedUser user, IDatabaseConnectionResolver database)
{
    internal async Task<OrderPromotionStockReservationFact?> ReserveForCreationAsync(
        OriginalOrderPromotionCheckoutCapture original, OrderPromotionReserveAuthority? authority,
        OrderPromotionReserveReceipt? reserve, PromotionClaimAllocationsSnapshot? h1,
        int maximumCartLines, int maximumPreparationBytes, int rowBudget, int maximumPoolRows,
        CancellationToken token)
    {
        var cart = OrderPromotionCheckoutFinalizationStore.CartRequest(original, maximumCartLines);
        if (cart is null || !Current(original) || db.Database.CurrentTransaction is not null
            || db.ChangeTracker.Entries().Any() || maximumPoolRows <= 0) return null;
        var prepared = await preparations.PrepareNewAsync(original, authority, reserve, h1,
            maximumPreparationBytes, rowBudget, token);
        if (prepared.Status != OrderPromotionStockPreparationStatus.Original || prepared.Preparation is not { } plan
            || plan.Stock.ClaimAllocationFingerprint != h1?.SnapshotFingerprint
            || plan.Stock.ScopeFingerprint != (h1?.ScopeFingerprint
                ?? AcceptedPromotionIntentMaterialCodec.ScopeIdentity(original.Envelope.Binding.Scope))
            || !Current(original)) return null;
        var b = original.Envelope.Binding; var key = b.Key;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '2s'", token);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", token);
        var cartLock = $"order.promotion-checkout.cart:{key.CartId:N}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({cartLock}, 0))", token);
        var locked = await db.Database.SqlQuery<Guid>($"""
            SELECT operation_id AS "Value" FROM "order".promotion_checkout_captures
            WHERE operation_id={key.OperationId} AND checkout_id={key.CheckoutId} AND cart_id={key.CartId}
                AND actor_user_id={b.ActorUserId} AND store_id={b.Scope.StoreId}
                AND intent_id={key.IntentId} AND claim_id={key.ClaimId}
                AND payload_fingerprint={original.Fingerprint} AND NOT pg_is_in_recovery()
            FOR UPDATE
            """).ToArrayAsync(token);
        if (locked.Length != 1 || locked[0] != key.OperationId || !Current(original)) return null;
        var now = await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
            """).SingleOrDefaultAsync(token);
        if (now == default || now >= plan.Stock.ExpiresAt
            || OrderPromotionCheckoutMaterializationIdentity.Create(original, authority, reserve, h1, now, rowBudget) is null
            || await db.Checkouts.AsNoTracking().AnyAsync(x => x.CheckoutId == key.CheckoutId || x.CartId == key.CartId, token))
            return null;
        if (!b.IsNoEligible)
        {
            var intent = await db.AcceptedPromotionIntents.FromSqlInterpolated($"""
                SELECT * FROM "order".accepted_promotion_intents WHERE operation_id={key.OperationId}
                    AND intent_id={key.IntentId} AND claim_id={key.ClaimId} AND checkout_id={key.CheckoutId}
                    AND cart_id={key.CartId} AND actor_user_id={b.ActorUserId} AND store_id={b.Scope.StoreId}
                    AND NOT pg_is_in_recovery() FOR UPDATE
                """).AsNoTracking().SingleOrDefaultAsync(token);
            if (intent is null || intent.Status != "Reserved" || intent.PromotionLifecycleFencedAt is null
                || intent.PromotionExpiryBarrierAt is not null || intent.PromotionCheckoutCreatedAt is not null
                || intent.PromotionCancelledAt is not null || intent.PromotionPostCheckoutOperationId is not null
                || intent.AcceptedPlanFingerprint != authority?.AcceptedPlanFingerprint
                || AcceptedPromotionIntentMaterialCodec.Decode(intent) is not { } material
                || now >= material.ValidUntil || AcceptedPromotionIntentMaterialCodec.ReadOriginalReservedReceipt(intent, material) != reserve)
                return null;
        }
        else if (await db.AcceptedPromotionIntents.AsNoTracking().AnyAsync(x => x.CartId == key.CartId
            || x.CheckoutId == key.CheckoutId || x.OperationId == key.OperationId, token))
            return null;
        await using var fence = await cartOwner.AcquireAsync(cart, tx.GetDbTransaction(), maximumCartLines, token);
        if (fence is null || !Current(original)) return null;
        var receipt = await inventory.ReserveAsync(plan.Stock, fence.OriginalCartHolds, rowBudget, maximumPoolRows, token);
        // Independent Inventory owner operation may have committed even if this read-only Order
        // transaction/response is lost. Keep original plan, never clear/reacquire a new identity.
        if (!Current(original)) return null;
        await fence.DisposeAsync();
        await tx.CommitAsync(token);
        return new(plan, receipt);
    }

    /// <summary>Strict recovery-only: no new proposal, reserve, cart conversion or price.</summary>
    internal async Task<OrderPromotionStockReservationFact?> ReadOriginalAsync(
        OriginalOrderPromotionCheckoutCapture original, int maximumPreparationBytes, int rowBudget, CancellationToken token)
    {
        var result = await preparations.ReadAsync(original, maximumPreparationBytes, rowBudget, token);
        return result.Status == OrderPromotionStockPreparationStatus.Original && result.Preparation is { } plan
            && Current(original) ? new(plan, await inventory.ReadAsync(plan.Stock, rowBudget, token)) : null;
    }

    private bool Current(OriginalOrderPromotionCheckoutCapture original) =>
        original?.Envelope.Binding is { } b && user.IsAuthenticated && user.UserId == b.ActorUserId
        && db.Database.IsNpgsql() && System.Transactions.Transaction.Current is null
        && OrderPromotionIntentScopeAuthority.Matches(b.Scope, commerce.Current, stores.Current)
        && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);
}
