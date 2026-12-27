using Microsoft.EntityFrameworkCore;
using Tooba.Returns.Contracts.History;
using Tooba.Returns.Domain.ValueObjects;
using Tooba.Returns.Infrastructure.Persistence;

namespace Tooba.Returns.Infrastructure.Adapters;

internal sealed class PromotionRefundHistoryReader(ReturnsDbContext db) : IPromotionRefundHistoryReader
{
    public async Task<IReadOnlyList<PromotionRefundHistoryRecord>> ReadAsync(
        IReadOnlyCollection<Guid> sellerOrderIds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (sellerOrderIds.Count is < 1 or > 200 || sellerOrderIds.Contains(Guid.Empty)
            || sellerOrderIds.Distinct().Count() != sellerOrderIds.Count)
            throw new ArgumentException("Invalid authorized seller order batch.", nameof(sellerOrderIds));
        var ids = sellerOrderIds.ToArray();
        var success = db.RefundAttempts.AsNoTracking().Where(x => x.Status == RefundAttemptStatus.Succeeded);
        var cases = await db.ReturnRequests.AsNoTracking().Where(x => ids.Contains(x.SellerOrderId)
            && (x.Status == ReturnRequestStatus.Completed || success.Any(a => a.ReturnRequestId == x.ReturnRequestId)))
            .Select(x => new { x.ReturnRequestId, x.CheckoutId, x.SellerOrderId, x.SellerPartyId,
                x.Status, x.PaymentId, x.Currency, x.RefundAmount, x.ApprovedAmount }).ToArrayAsync(token);
        var caseIds = cases.Select(x => x.ReturnRequestId).ToArray();
        var attempts = await success.Where(x => caseIds.Contains(x.ReturnRequestId))
            .Select(x => new { x.RefundAttemptId, x.ReturnRequestId, x.PaymentId, x.Amount, x.Currency, x.CompletedAt }).ToArrayAsync(token);
        var byCase = attempts.ToLookup(x => x.ReturnRequestId);
        return cases.Select(r =>
        {
            var rows = byCase[r.ReturnRequestId];
            var one = rows.Count() == 1 ? rows.Single() : null;
            var valid = r.Status == ReturnRequestStatus.Completed && one is not null && one.RefundAttemptId != Guid.Empty
                && one.PaymentId != Guid.Empty && one.PaymentId == r.PaymentId && one.CompletedAt.HasValue
                && one.Currency == r.Currency && one.Amount > 0 && one.Amount == (r.ApprovedAmount ?? r.RefundAmount);
            return new PromotionRefundHistoryRecord(r.ReturnRequestId, r.CheckoutId, r.SellerOrderId, r.SellerPartyId,
                r.PaymentId, one?.RefundAttemptId, one?.Amount, r.Currency, one?.CompletedAt, valid);
        }).ToArray();
    }
}
