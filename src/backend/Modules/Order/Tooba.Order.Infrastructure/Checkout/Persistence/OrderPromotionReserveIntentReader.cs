using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Persistence;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Reads exactly one durable accepted intent under the current authenticated buyer and database.
/// No ambient enlistment, guessed owner scope, guest authority, or economic write.</summary>
internal sealed class OrderPromotionReserveIntentReader(OrderDbContext db, ICurrentCommerceContext commerce,
    ICurrentAuthenticatedUser user, IClock clock, IDatabaseConnectionResolver database, ICurrentStoreCommerceContext stores)
    : IOrderPromotionReserveIntentReader, IOrderPromotionClaimRecoveryReader
{
    public Task<OrderPromotionReserveAuthority?> ReadAsync(OrderPromotionReserveLookup key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (key is null || key.OperationId == Guid.Empty || key.IntentId == Guid.Empty || key.ClaimId == Guid.Empty
            || key.CheckoutId == Guid.Empty || key.CartId == Guid.Empty) return Task.FromResult<OrderPromotionReserveAuthority?>(null);
        return ReadCoreAsync(key.CheckoutId, key.CartId, key.OperationId, key.ClaimId, key.IntentId, false, token);
    }

    public Task<OrderPromotionReserveAuthority?> ReadRecoveryAsync(OrderPromotionClaimRecoveryLookup key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (key is null || key.CheckoutId == Guid.Empty || key.CartId == Guid.Empty || key.ClaimId == Guid.Empty
            || key.ReserveOperationId == Guid.Empty || key.ClaimId.HasValue == key.ReserveOperationId.HasValue)
            return Task.FromResult<OrderPromotionReserveAuthority?>(null);
        return ReadCoreAsync(key.CheckoutId, key.CartId, key.ReserveOperationId, key.ClaimId, null, true, token);
    }

    private async Task<OrderPromotionReserveAuthority?> ReadCoreAsync(Guid checkout, Guid cart, Guid? operation,
        Guid? claim, Guid? intentId, bool recovery, CancellationToken token)
    {
        var context = commerce.Current; var store = stores.Current; var actor = user.UserId;
        bool Current() => System.Transactions.Transaction.Current is null
            && ReferenceEquals(context, commerce.Current) && context is not null
            && ReferenceEquals(store, stores.Current) && store?.MerchandisingStoreId is Guid storeId && storeId != Guid.Empty
            && actor.HasValue && actor.Value != Guid.Empty && user.IsAuthenticated && user.UserId == actor
            && db.Database.IsNpgsql() && db.Database.CurrentTransaction is null
            && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database),
                StringComparison.Ordinal);
        if (!Current()) return null;
        // Each branch is an indexed one-row lookup; checkout, cart, store and actor predicates are
        // always applied in SQL before any material is decoded. No fallback lookup on checkout alone.
        FormattableString query = operation.HasValue ? (FormattableString)$"""
            SELECT * FROM "order".accepted_promotion_intents
            WHERE operation_id={operation.Value} AND store_id={store!.MerchandisingStoreId}
                AND checkout_id={checkout} AND cart_id={cart} AND actor_user_id={actor!.Value} AND NOT pg_is_in_recovery()
            """ : (FormattableString)$"""
            SELECT * FROM "order".accepted_promotion_intents
            WHERE claim_id={claim!.Value} AND store_id={store!.MerchandisingStoreId}
                AND checkout_id={checkout} AND cart_id={cart} AND actor_user_id={actor!.Value} AND NOT pg_is_in_recovery()
            """;
        var rows = db.AcceptedPromotionIntents.FromSqlInterpolated(query).AsNoTracking();
        if (claim.HasValue) rows = rows.Where(x => x.ClaimId == claim.Value);
        if (intentId.HasValue) rows = rows.Where(x => x.IntentId == intentId.Value);
        var intent = await rows.SingleOrDefaultAsync(token);
        if (!Current() || intent is null || intent.Status is not ("ReservePending" or "Reserved" or "CompensationPending" or "Released" or "Rejected")
            || AcceptedPromotionIntentMaterialCodec.Decode(intent) is not { } material
            || !OrderPromotionIntentScopeAuthority.Matches(material.Scope, context, store)) return null;
        var now = clock.UtcNow;
        if (now < material.ValidFrom || now < intent.AcceptedAt) return null;
        return new(intent.OperationId, intent.IntentId, intent.ClaimId, intent.CheckoutId, intent.CartId,
            intent.CartVersion, intent.IntentSchemaVersion, intent.CustomerId, intent.ActorUserId,
            intent.AcceptedPlanFingerprint, intent.PolicyVersion, material,
            recovery || intent.Status != "ReservePending" || now >= material.ValidUntil);
    }
}
