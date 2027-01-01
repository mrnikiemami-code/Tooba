using System.Data.Common;

namespace Tooba.Inventory.Contracts.Checkout;

/// <summary>Trusted local owner integration for original S16 stock vector. The caller independently
/// verifies primary H0/H1 and holds the actual Cart owner fence; the original Cart binding map
/// is not a bearer credential. No public endpoint or remote transaction transport.</summary>
public interface IPromotionCheckoutStockOwnerPort
{
    /// <summary>Actual all-or-nothing Inventory local transaction and independent readback.
    /// A transport/commit exception is Unknown, requiring exact original recovery.</summary>
    Task<PromotionCheckoutStockResult> ReserveAsync(PromotionCheckoutStockRequest request,
        IReadOnlyDictionary<Guid, Guid> originalCartHolds, int maximumRows, int maximumPoolRows,
        CancellationToken token);

    /// <summary>Read exact original primary receipt, including historical disposition.
    /// Missing never means proven no-effect.</summary>
    Task<PromotionCheckoutStockResult> ReadAsync(PromotionCheckoutStockRequest request,
        int maximumRows, CancellationToken token);

    /// <summary>Independently prove the original complete receipt and lock all its actual live
    /// reservation rows for the caller's same co-located Order local primary transaction.
    /// Locks survive return until that transaction commits/rolls back. No owner mutation or
    /// lifetime extension; caller must check original deadlines immediately before commit.</summary>
    Task<PromotionCheckoutStockResult> LockForOrderAsync(PromotionCheckoutStockRequest request,
        DbTransaction transaction, int maximumRows, CancellationToken token);
}
