using Tooba.Order.Domain.Checkout;
using Tooba.Order.Contracts.Storefront;

namespace Tooba.Order.Application.Checkout.Process;

/// <summary>Order-owned persistence seam for accepted Promotion intent and receipt recovery.</summary>
public interface IAcceptedPromotionIntentStore
{
    Task<AcceptedPromotionIntent?> FindByOperationIdAsync(Guid operationId, CancellationToken token);
    Task<AcceptedPromotionIntent?> FindByCheckoutIdAsync(Guid checkoutId, CancellationToken token);
    Task AddAndSaveAsync(AcceptedPromotionIntent intent, CancellationToken token);
    Task SaveChangesAsync(CancellationToken token);

    // S14-08 independent primary protocol: no tracked entity or ambient transaction.
    Task<AcceptedPromotionIntent?> ReadOwnedAsync(OrderPromotionReserveLookup key, Guid actorId, CancellationToken token);
    Task<bool> TryInsertAcceptedAsync(AcceptedPromotionIntent intent, CancellationToken token);
    Task<bool> TryTransitionAsync(AcceptedPromotionIntent next, string expectedStatus, DateTimeOffset expectedUpdatedAt,
        CancellationToken token);
}
