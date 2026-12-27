namespace Tooba.Payment.Contracts.Settlement;

/// <summary>Actual immutable allocation from a successful customer payment, not shipping or payout.</summary>
public sealed record PromotionPaymentHistoryAllocation(Guid AllocationId, Guid SellerOrderId, decimal Amount, string Currency);
/// <summary>Verified successful payment; missing time or inconsistent allocations must not prove a purchase.</summary>
public sealed record PromotionPaymentHistoryRecord(Guid CheckoutId, Guid PaymentId, DateTimeOffset? CompletedAt,
    string Currency, bool AllocationsComplete, IReadOnlyList<PromotionPaymentHistoryAllocation> Allocations);
/// <summary>Read-only payment owner; checkout IDs must come from the authorized Order history reader.</summary>
public interface IPromotionPaymentHistoryReader
{
    /// <summary>All successful payment records for 1–100 checkout IDs, including ambiguous duplicates.</summary>
    Task<IReadOnlyList<PromotionPaymentHistoryRecord>> ReadSuccessfulAsync(IReadOnlyCollection<Guid> checkoutIds,
        CancellationToken token);
}
