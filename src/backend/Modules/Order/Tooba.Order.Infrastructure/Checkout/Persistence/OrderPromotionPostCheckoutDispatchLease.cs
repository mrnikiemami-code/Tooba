namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>One exact in-process capability minted only by the trusted Order dispatcher after
/// the independent primary decision read. No unauthenticated request can mint it.</summary>
internal sealed class OrderPromotionPostCheckoutDispatchLease
{
    private readonly AsyncLocal<OrderPromotionPostCheckoutFact?> current = new();
    internal OrderPromotionPostCheckoutFact? Current => current.Value;

    internal IDisposable Enter(OrderPromotionPostCheckoutFact fact)
    {
        if (current.Value is not null) throw new InvalidOperationException("Nested Promotion terminal dispatch.");
        current.Value = fact with { Receipt = null };
        return new Exit(this);
    }

    private sealed class Exit(OrderPromotionPostCheckoutDispatchLease owner) : IDisposable
    {
        public void Dispose() => owner.current.Value = null;
    }
}
