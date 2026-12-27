using Microsoft.EntityFrameworkCore;
using Tooba.Payment.Contracts.Settlement;
using Tooba.Payment.Domain.Aggregates;
using Tooba.Payment.Domain.ValueObjects;
using Tooba.Payment.Infrastructure.Persistence;

namespace Tooba.Payment.Infrastructure.Adapters;

internal sealed class PromotionPaymentHistoryReader(PaymentDbContext db) : IPromotionPaymentHistoryReader
{
    public async Task<IReadOnlyList<PromotionPaymentHistoryRecord>> ReadSuccessfulAsync(
        IReadOnlyCollection<Guid> checkoutIds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (checkoutIds.Count is < 1 or > 100 || checkoutIds.Contains(Guid.Empty)
            || checkoutIds.Distinct().Count() != checkoutIds.Count)
            throw new ArgumentException("Invalid authorized checkout batch.", nameof(checkoutIds));
        var keys = checkoutIds.ToArray();
        var payments = await db.Payments.AsNoTracking().Where(x => keys.Contains(x.CheckoutId)
            && x.Status == PaymentStatus.Succeeded)
            .Select(x => new { x.CheckoutId, x.PaymentId, x.CompletedAt, x.Amount, x.Currency }).ToArrayAsync(token);
        var paymentIds = payments.Select(x => x.PaymentId).ToArray();
        var allocations = await db.Allocations.AsNoTracking().Where(x => paymentIds.Contains(x.PaymentId)).ToArrayAsync(token);
        var byPayment = allocations.ToLookup(x => x.PaymentId);
        return payments.Select(p =>
        {
            var rows = byPayment[p.PaymentId].ToArray();
            var sellerRows = rows.Where(a => a.TargetKind == PaymentAllocationTargetKind.SellerOrder).ToArray();
            var valid = false;
            try
            {
                valid = p.Amount > 0 && rows.Length > 0 && sellerRows.Length > 0
                    && rows.All(a => a.AllocationId != Guid.Empty && a.SellerOrderId != Guid.Empty
                        && a.AllocatedAmount > 0 && a.Currency == p.Currency && Enum.IsDefined(a.TargetKind))
                    && rows.Select(a => a.AllocationId).Distinct().Count() == rows.Length
                    && sellerRows.Select(a => a.SellerOrderId).Distinct().Count() == sellerRows.Length
                    && rows.Sum(a => a.AllocatedAmount) == p.Amount;
            }
            catch (OverflowException) { /* Invalid allocation proof. */ }
            return new PromotionPaymentHistoryRecord(p.CheckoutId, p.PaymentId, p.CompletedAt, p.Currency, valid,
                sellerRows.Select(a => new PromotionPaymentHistoryAllocation(a.AllocationId, a.SellerOrderId,
                    a.AllocatedAmount, a.Currency)).ToArray());
        }).ToArray();
    }
}
