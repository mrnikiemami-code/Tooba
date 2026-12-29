using Microsoft.EntityFrameworkCore;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Infrastructure.Persistence;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>EF persistence for Order-owned accepted Promotion intent and exact receipt recovery.</summary>
public sealed class AcceptedPromotionIntentStore(OrderDbContext db) : IAcceptedPromotionIntentStore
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
}
