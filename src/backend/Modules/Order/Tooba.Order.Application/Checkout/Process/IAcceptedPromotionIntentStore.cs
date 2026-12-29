using Tooba.Order.Domain.Checkout;

namespace Tooba.Order.Application.Checkout.Process;

/// <summary>Order-owned persistence seam for accepted Promotion intent and receipt recovery.</summary>
public interface IAcceptedPromotionIntentStore
{
    Task<AcceptedPromotionIntent?> FindByOperationIdAsync(Guid operationId, CancellationToken token);
    Task<AcceptedPromotionIntent?> FindByCheckoutIdAsync(Guid checkoutId, CancellationToken token);
    Task AddAndSaveAsync(AcceptedPromotionIntent intent, CancellationToken token);
    Task SaveChangesAsync(CancellationToken token);
}
