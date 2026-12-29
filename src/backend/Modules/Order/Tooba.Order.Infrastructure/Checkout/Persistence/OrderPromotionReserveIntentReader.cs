using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Persistence;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Persistence;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Reads exactly one durable accepted intent under the current authenticated buyer and database.
/// No ambient enlistment, guessed owner scope, guest authority, or economic write.</summary>
internal sealed class OrderPromotionReserveIntentReader(OrderDbContext db, ICurrentCommerceContext commerce,
    ICurrentAuthenticatedUser user, IClock clock, IDatabaseConnectionResolver database) : IOrderPromotionReserveIntentReader
{
    public async Task<OrderPromotionReserveAuthority?> ReadAsync(OrderPromotionReserveLookup key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var context = commerce.Current;
        var actor = user.UserId;
        bool Current() => System.Transactions.Transaction.Current is null
            && ReferenceEquals(context, commerce.Current) && context is not null
            && actor.HasValue && actor.Value != Guid.Empty && user.IsAuthenticated && user.UserId == actor
            && db.Database.IsNpgsql() && db.Database.CurrentTransaction is null
            && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database),
                StringComparison.Ordinal);
        if (key is null || key.OperationId == Guid.Empty || key.IntentId == Guid.Empty || key.ClaimId == Guid.Empty
            || key.CheckoutId == Guid.Empty || key.CartId == Guid.Empty || !Current()) return null;
        // Unique operation lookup on the owner primary. All identity/actor conditions are applied before materialization.
        var intent = await db.AcceptedPromotionIntents.FromSqlInterpolated($"""
            SELECT * FROM "order".accepted_promotion_intents
            WHERE operation_id={key.OperationId} AND intent_id={key.IntentId} AND claim_id={key.ClaimId}
                AND checkout_id={key.CheckoutId} AND cart_id={key.CartId} AND actor_user_id={actor!.Value}
                AND NOT pg_is_in_recovery()
            """).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (!Current() || intent is null || intent.Status is not ("ReservePending" or "Reserved" or "CompensationPending" or "Released" or "Rejected")
            || AcceptedPromotionIntentMaterialCodec.Decode(intent) is not { } material) return null;
        var scope = material.Scope;
        if (scope.DeploymentId != context!.Edition.DeploymentId || scope.Edition != context.Edition.Edition.ToString()
            || scope.TenantId != context.Tenant?.TenantId.Value
            || (context.Edition.Edition switch
            {
                ToobaEdition.Marketplace => context.Tenant is not null,
                ToobaEdition.SingleStore => context.Tenant is not { Status: TenantStatus.Active } tenant
                    || tenant.ConnectionReference != context.DatabaseConnectionReference,
                _ => true
            })) return null;
        var now = clock.UtcNow;
        if (now < material.ValidFrom || now < intent.AcceptedAt) return null;
        // Once expired or already advanced, the stable operation is read/replay-only, never a new financial hold.
        return new(intent.OperationId, intent.IntentId, intent.ClaimId, intent.CheckoutId, intent.CartId,
            intent.CartVersion, intent.IntentSchemaVersion, intent.CustomerId, intent.ActorUserId,
            intent.AcceptedPlanFingerprint, intent.PolicyVersion, material,
            intent.Status != "ReservePending" || now >= material.ValidUntil);
    }
}
