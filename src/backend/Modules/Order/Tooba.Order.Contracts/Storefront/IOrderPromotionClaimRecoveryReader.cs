namespace Tooba.Order.Contracts.Storefront;

/// <summary>Read-only lookup for the original accepted intent under an authenticated checkout/cart owner.
/// Exactly one known claim ID or original reserve operation ID is required.</summary>
public sealed record OrderPromotionClaimRecoveryLookup(Guid CheckoutId, Guid CartId, Guid? ClaimId, Guid? ReserveOperationId);

/// <summary>Reads the original durable owner record; never issues a new reserve or terminal capability.
/// For terminal operation IDs the independent lifecycle owner must supply the exact durable fact.</summary>
public interface IOrderPromotionClaimRecoveryReader
{
    /// <summary>مجوز بازیابی دقیق تعهد را از مالک می‌خواند.</summary>
    Task<OrderPromotionReserveAuthority?> ReadRecoveryAsync(OrderPromotionClaimRecoveryLookup key, CancellationToken token);
}
