using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Persistence;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Owner-only after-commit dispatch/retry. The original exact intent is looked up in the
/// current owner scope; never dispatch from an uncommitted or caller-constructed event.
/// Worker calls are allowed only through this internal use case, not a public endpoint.
/// No Order transaction/lock remains open when calling Promotion.</summary>
internal sealed class OrderPromotionPostCheckoutDispatcher(DbContextOptions<OrderDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, OrderPromotionPostCheckoutDispatchLease lease, IEnumerable<IPromotionClaimsV2> providers,
    ILogger<OrderPromotionPostCheckoutDispatcher> logger)
{
    internal async Task<OrderPromotionPostCheckoutReceipt?> DispatchAsync(OrderPromotionReserveLookup key, Guid terminalOperationId, Guid orderEventId, CancellationToken token, Guid? compensationEventId = null)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current; var store = stores.Current; var actor = user.UserId; var authenticated = user.IsAuthenticated;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null && store is not null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && user.IsAuthenticated == authenticated && user.UserId == actor
            && (authenticated ? actor.HasValue && actor.Value != Guid.Empty : actor is null);
        bool Routed(OrderDbContext db) => Current() && db.Database.IsNpgsql() && db.Database.CurrentTransaction is null
            && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);
        if (!Current() || !OrderPromotionPostCheckoutQuery.Valid(key)
            || terminalOperationId == Guid.Empty || orderEventId == Guid.Empty || compensationEventId == Guid.Empty) return null;
        var selected = providers.Take(2).ToArray();
        if (selected.Length != 1) return null;
        async Task<OrderPromotionPostCheckoutFact?> ReadAsync()
        {
            await using var db = new OrderDbContext(options);
            if (!Routed(db)) return null;
            var rows = OrderPromotionPostCheckoutQuery.ByKey(db, key, store!.MerchandisingStoreId, false);
            if (authenticated) rows = rows.Where(x => x.ActorUserId == actor);
            var row = await rows.SingleOrDefaultAsync(token);
            return Current() && row is not null && OrderPromotionPostCheckoutEvidence.Read(row) is { } found
                && found.OperationId == terminalOperationId && found.EventId == orderEventId
                && (!compensationEventId.HasValue || found.Compensation?.EventId == compensationEventId)
                && OrderPromotionIntentScopeAuthority.Matches(found.Scope, context, store) ? found : null;
        }
        try
        {
            var fact = await ReadAsync();
            if (!Current() || fact is null) return null;
            if (fact.Receipt is not null) return fact.Receipt;
            OrderPromotionPostCheckoutReceipt? receipt;
            using (lease.Enter(fact))
            {
                var promotion = selected[0];
                var response = fact.Material.Operation == OrderPromotionTerminalOperation.Commit
                    ? await promotion.CommitAsync(new(fact.OperationId, key.ClaimId, key.CheckoutId, 1,
                        key.IntentId, fact.OrderId!.Value, fact.EventId), token)
                    : await promotion.ReleaseAsync(new(fact.OperationId, key.ClaimId, key.CheckoutId, 1,
                        key.IntentId, fact.OrderId, fact.EventId, (PromotionClaimReleaseReason)fact.Material.Reason), token);
                receipt = response.IsSuccess ? Project(fact, response.Value) : null;
                if (receipt is null && Current())
                {
                    var recovered = await promotion.GetAsync(new(key.CheckoutId, key.CartId, OperationId: fact.OperationId), token);
                    receipt = recovered.IsSuccess ? Project(fact, recovered.Value.Receipt) : null;
                }
            }
            // Both interactive and exact scoped worker may recover this terminal operation;
            // any stale rejection is retained only when the independent owner barrier binds it.
            if (!Current() || !fact.Matches(receipt)) return null;
            await using (var db = new OrderDbContext(options))
            {
                if (!Routed(db)) return null;
                var json = OrderPromotionPostCheckoutEvidence.Encode(receipt!);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE "order".accepted_promotion_intents SET promotion_post_checkout_receipt_json=CAST({json} AS jsonb)
                    WHERE intent_id={key.IntentId} AND operation_id={key.OperationId} AND claim_id={key.ClaimId}
                      AND checkout_id={key.CheckoutId} AND cart_id={key.CartId} AND store_id={fact.Scope.StoreId}
                      AND actor_user_id={fact.ActorUserId} AND customer_id={fact.CustomerId}
                      AND promotion_post_checkout_operation_id={fact.OperationId} AND promotion_post_checkout_event_id={fact.EventId}
                      AND promotion_post_checkout_receipt_json IS NULL AND NOT pg_is_in_recovery()
                    """, token);
            }
            var durable = await ReadAsync();
            return Current() && durable is not null && (durable with { Receipt = null }) == fact
                && durable.Receipt == receipt ? receipt : null;
        }
        catch (Exception ex)
        {
            token.ThrowIfCancellationRequested();
            logger.LogWarning("Promotion post-checkout dispatch unresolved: {FailureType}", ex.GetType().Name);
            return null;
        }
    }

    internal static OrderPromotionPostCheckoutReceipt? Project(OrderPromotionPostCheckoutFact fact, PromotionClaimReceipt? receipt)
    {
        if (receipt is not { EventId: Guid evt, Claim: { Version: 2 } claim }
            || claim.ClaimId != receipt.ClaimId) return null;
        var status = claim.Status switch
        {
            PromotionClaimStatus.Consumed => "Consumed",
            PromotionClaimStatus.Released => "Released",
            PromotionClaimStatus.Expired => "Expired",
            _ => null
        };
        if (status is null) return null;
        var projected = new OrderPromotionPostCheckoutReceipt(receipt.OperationId, receipt.ClaimId, claim.CheckoutId,
            claim.Version, claim.ExpiresAt, evt, status, receipt.RejectionCode);
        return fact.Matches(projected) ? projected : null;
    }
}
