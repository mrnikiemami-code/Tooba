namespace Tooba.Returns.Contracts.History;

/// <summary>One actual refund case. Unverified data is explicitly distinguished from no successful refunds.</summary>
public sealed record PromotionRefundHistoryRecord(Guid ReturnRequestId, Guid CheckoutId, Guid SellerOrderId,
    Guid SellerId, Guid? PaymentId, Guid? RefundAttemptId, decimal? Amount, string Currency,
    DateTimeOffset? CompletedAt, bool Verified);
/// <summary>Exact refund read for authorized seller orders. Not the truncated admin timeline.</summary>
public interface IPromotionRefundHistoryReader
{
    /// <summary>Every completed case or successful attempt for 1–200 seller order IDs, with no take/truncation.</summary>
    Task<IReadOnlyList<PromotionRefundHistoryRecord>> ReadAsync(IReadOnlyCollection<Guid> sellerOrderIds,
        CancellationToken token);
}
