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
        // Keep completed cases without a succeeded attempt and non-completed cases with
        // a succeeded attempt, so inconsistent history still fails closed. Read in one statement.
        var caseRows = await (from request in db.ReturnRequests.AsNoTracking()
                .Where(x => ids.Contains(x.SellerOrderId))
            join attempt in success on request.ReturnRequestId equals attempt.ReturnRequestId into joined
            from attempt in joined.DefaultIfEmpty()
            where request.Status == ReturnRequestStatus.Completed || attempt != null
            select new { Case = new { request.ReturnRequestId, request.CheckoutId, request.SellerOrderId,
                request.SellerPartyId, request.Status, request.PaymentId, request.Currency,
                request.RefundAmount, request.ApprovedAmount }, Attempt = attempt }).ToArrayAsync(token);
        return caseRows.GroupBy(x => x.Case).Select(group =>
        {
            var r = group.Key;
            var rows = group.Select(x => x.Attempt).Where(x => x is not null).Select(x => x!).ToArray();
            var one = rows.Length == 1 ? rows[0] : null;
            var valid = r.Status == ReturnRequestStatus.Completed && one is not null && one.RefundAttemptId != Guid.Empty
                && one.PaymentId != Guid.Empty && one.PaymentId == r.PaymentId && one.CompletedAt.HasValue
                && one.Currency == r.Currency && one.Amount > 0 && one.Amount == (r.ApprovedAmount ?? r.RefundAmount);
            return new PromotionRefundHistoryRecord(r.ReturnRequestId, r.CheckoutId, r.SellerOrderId, r.SellerPartyId,
                r.PaymentId, one?.RefundAttemptId, one?.Amount, r.Currency, one?.CompletedAt, valid);
        }).ToArray();
    }
}
