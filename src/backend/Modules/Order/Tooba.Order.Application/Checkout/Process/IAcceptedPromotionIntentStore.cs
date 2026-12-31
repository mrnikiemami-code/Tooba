using Tooba.Order.Domain.Checkout;
using Tooba.Order.Contracts.Storefront;

namespace Tooba.Order.Application.Checkout.Process;

/// <summary>Order-owned persistence seam for accepted Promotion intent and receipt recovery.</summary>
public interface IAcceptedPromotionIntentStore
{
    // Only the independent scoped primary protocol. No raw identity lookup, tracked
    // mutation or ambient transaction is exposed to an Order use case.
    Task<AcceptedPromotionIntent?> ReadOwnedAsync(OrderPromotionReserveLookup key, Guid actorId, CancellationToken token);
    Task<bool> TryInsertAcceptedAsync(AcceptedPromotionIntent intent, CancellationToken token);
    Task<bool> TryTransitionAsync(AcceptedPromotionIntent next, string expectedStatus, DateTimeOffset expectedUpdatedAt,
        CancellationToken token);
}
