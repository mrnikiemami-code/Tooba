using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.PurchaseVerification;
using Tooba.Order.Domain.Enums;
using Tooba.Order.Infrastructure.Persistence;

namespace Tooba.Order.Infrastructure.PurchaseVerification;

internal sealed class PromotionPurchaseHistoryReader(OrderDbContext db) : IPromotionPurchaseHistoryReader
{
    private const int PageSize = 100;
    public async Task<PromotionPurchaseHistoryPage> ReadPageAsync(PromotionPurchaseHistoryQuery query, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (query.BuyerUserId == Guid.Empty || string.IsNullOrWhiteSpace(query.Market) || query.Market.Length > 16
            || query.ExcludedCartId == Guid.Empty || query.After?.CheckoutId == Guid.Empty
            || query.SellerIds is { } ids && (ids.Count == 0 || ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Count))
            throw new ArgumentException("Invalid authorized purchase history scope.", nameof(query));

        var eligibleOrders = db.SellerOrders.AsNoTracking().Where(x => x.Status == SellerOrderStatus.Paid);
        if (query.SellerIds is { } sellers)
        {
            var scope = sellers.ToArray();
            eligibleOrders = eligibleOrders.Where(x => scope.Contains(x.SellerPartyId));
        }
        var owned = db.Checkouts.AsNoTracking().Where(x => x.PlacedByUserId == query.BuyerUserId
            && x.Market == query.Market && x.Mode == OrderMode.OnlinePurchase && x.SubmittedAt < query.Before
            && (query.ExcludedCartId == null || x.CartId != query.ExcludedCartId)
            && eligibleOrders.Any(o => o.CheckoutId == x.CheckoutId));
        if (query.After is { } after) owned = owned.Where(x => x.CheckoutId.CompareTo(after.CheckoutId) > 0);
        // Take applies to the ordered checkout subquery, NOT to its joined seller rows.
        // A single SQL statement gives the page and all scoped paid orders in one image.
        var selected = owned.OrderBy(x => x.CheckoutId).Take(PageSize + 1);
        var rows = await (from checkout in selected
                          join order in eligibleOrders on checkout.CheckoutId equals order.CheckoutId
                          select new { checkout.CheckoutId, CheckoutCurrency = checkout.Currency,
                              order.SellerOrderId, order.SellerPartyId, OrderCurrency = order.Currency }).ToArrayAsync(token);
        var groups = rows.GroupBy(x => (x.CheckoutId, x.CheckoutCurrency)).OrderBy(x => x.Key.CheckoutId).ToArray();
        var page = groups.Take(PageSize).Select(g => new PromotionPurchaseHistoryCheckout(
            g.Key.CheckoutId, g.Key.CheckoutCurrency, g.OrderBy(o => o.SellerOrderId)
                .Select(o => new PromotionPurchaseHistoryOrder(o.SellerOrderId, o.SellerPartyId, o.OrderCurrency)).ToArray())).ToArray();
        return new(page, groups.Length > PageSize ? new(page[^1].CheckoutId) : null);
    }
}
