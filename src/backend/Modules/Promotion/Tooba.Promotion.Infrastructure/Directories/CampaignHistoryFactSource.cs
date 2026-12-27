using System.Data.Common;
using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.PurchaseVerification;
using Tooba.Payment.Contracts.Settlement;
using Tooba.Pricing.Contracts.Dtos;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Returns.Contracts.History;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Reads current facts once per buyer/market/cart/instant; no result or customer data enters a shared cache.
internal sealed class CampaignHistoryFactSource(ICurrentCommerceContext commerce, ICurrentStoreCommerceContext storeCommerce,
    IPromotionPurchaseHistoryReader orders, IPromotionPaymentHistoryReader payments,
    IPromotionRefundHistoryReader refunds, IHistoricalCurrencyRateReader rates) : IEligibilityContextFactSource
{
    public IReadOnlySet<string> Facts { get; } = new HashSet<string>(StringComparer.Ordinal)
        { "first_purchase", "history_order_count", "history_purchase_amount" };

    private sealed record Scope(Guid Buyer, string Market, Guid? Cart, DateTimeOffset At);
    // Null seller means the authorized platform/store-wide history, not only the sellers currently in the basket.
    private sealed record Measure(Guid? Seller, CampaignHistoryWindow Window, string? Currency);
    private sealed record VerifiedPayment(PromotionPaymentHistoryRecord Payment,
        IReadOnlyDictionary<Guid, PromotionPaymentHistoryAllocation> ByOrder);
    private sealed class Accumulator
    {
        public bool Known { get; set; } = true;
        public int Count { get; set; }
        public decimal Amount { get; set; }
        public HashSet<(Guid Id, long Version)> Rates { get; } = [];
    }

    public async Task<IReadOnlyDictionary<EligibilityFactKey, EligibilityFactValue>> ReadAsync(
        IReadOnlyList<EligibilityFactRequest> requests, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var current = EligibilityCommerceScope.Require(commerce);
        var store = storeCommerce.Current ?? throw new InvalidOperationException("Store commerce is unresolved.");
        var zone = ResolveZone(store.TimeZoneId);
        var filtered = new List<(EligibilityFactRequest Request, Scope Scope, Measure Measure)>();
        foreach (var request in requests)
        {
            if (!ReferenceEquals(current, request.Commerce) || request.BuyerUserId is not Guid user || user == Guid.Empty
                || request.AuthorizedSellers.Count == 0 || request.AuthorizedSellers.Contains(Guid.Empty)
                || request.HasCart && (request.CartId is null || request.CartId == Guid.Empty)
                || !request.HasCart && request.CartId is not null
                || !string.Equals(store.SalesChannel?.Trim(), request.Channel, StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(request.Market)
                || !(store.AllowedMarkets is { } allowed ? allowed.Contains(request.Market) : store.Market == request.Market)
                || request.Node.PredicateFact is not { } fact || !Facts.Contains(fact))
                continue;
            var seller = request.Node.ScopeSellerId ?? request.CampaignSellerId;
            if (seller is Guid owner && (owner == Guid.Empty || !request.AuthorizedSellers.Contains(owner)
                || request.CampaignSellerId is { } campaignOwner && campaignOwner != owner)) continue;
            var node = request.Node;
            var window = CampaignHistoryWindow.Create(fact == "first_purchase" ? "all" : node.HistoryWindow,
                node.ValueWindowDays, node.ValueDateFrom, node.ValueDateTo, request.EvaluatedAt, zone);
            var currency = fact == "history_purchase_amount" ? node.ValueCurrency : null;
            if (window is null || fact == "history_purchase_amount" && !IsCurrency(currency)) continue;
            filtered.Add((request, new(user, request.Market, request.CartId, request.EvaluatedAt), new(seller, window, currency)));
        }

        var result = new Dictionary<EligibilityFactKey, EligibilityFactValue>();
        foreach (var group in filtered.GroupBy(x => x.Scope))
        {
            token.ThrowIfCancellationRequested();
            var accumulators = group.Select(x => x.Measure).Distinct().ToDictionary(x => x, _ => new Accumulator());
            try { await LoadAsync(group.Key, accumulators, token); }
            catch (Exception ex) when (!token.IsCancellationRequested && OwnerUnavailable(ex)) { continue; }
            foreach (var (request, _, measure) in group)
            {
                var value = accumulators[measure];
                if (!value.Known) continue;
                var history = measure.Currency is null ? new EligibilityHistory(value.Count, null)
                    : new EligibilityHistory(null, value.Amount);
                var versions = value.Rates.OrderBy(x => x.Id).ThenBy(x => x.Version)
                    .Select(x => new CampaignEligibilitySourceVersion(request.Node.NodeId, "pricing.historical-rate",
                        x.Id.ToString("D"), x.Version.ToString(CultureInfo.InvariantCulture))).ToArray();
                result.Add(request.Key, new(History: history, Versions: versions));
            }
        }
        if (!ReferenceEquals(current, commerce.Current) || !ReferenceEquals(store, storeCommerce.Current))
            return new Dictionary<EligibilityFactKey, EligibilityFactValue>();
        return result;
    }

    private async Task LoadAsync(Scope scope, Dictionary<Measure, Accumulator> totals, CancellationToken token)
    {
        PromotionPurchaseHistoryCursor? cursor = null;
        do
        {
            token.ThrowIfCancellationRequested();
            // Once a measure is unknown it cannot become known again. Do not fetch the
            // paid rows of its exclusive sellers on later pages.
            var active = totals.Where(x => x.Value.Known).Select(x => x.Key).ToArray();
            if (active.Length == 0) return;
            var sellers = active.Any(x => x.Seller is null) ? null
                : active.Select(x => x.Seller!.Value).Distinct().ToArray();
            var page = await orders.ReadPageAsync(new(scope.Buyer, scope.Market, scope.Cart, scope.At, sellers, cursor), token);
            if (!ValidPage(page, cursor, sellers))
            {
                foreach (var total in totals.Values) total.Known = false;
                return;
            }
            if (page.Checkouts.Count == 0) return;
            var ids = page.Checkouts.Select(x => x.CheckoutId).ToHashSet();
            var paid = await payments.ReadSuccessfulAsync(ids, token);
            if (paid.Any(x => !ids.Contains(x.CheckoutId))
                || paid.Select(x => x.PaymentId).Distinct().Count() != paid.Count)
            {
                foreach (var total in totals.Values) total.Known = false;
                return;
            }
            var byCheckout = paid.ToLookup(x => x.CheckoutId);
            var verified = page.Checkouts.ToDictionary(x => x.CheckoutId, x =>
            {
                var payment = byCheckout[x.CheckoutId].Count() == 1 ? byCheckout[x.CheckoutId].Single() : null;
                return ValidPayment(x, payment) ? new VerifiedPayment(payment!, payment!.Allocations.ToDictionary(a => a.SellerOrderId)) : null;
            });

            // Partition each bounded checkout once, rather than scanning/materializing the
            // same seller orders for every measure in both the refund and accumulation passes.
            var scopedOrders = page.Checkouts.ToDictionary(x => x.CheckoutId, x => x.Orders
                .GroupBy(o => o.SellerId).ToDictionary(g => g.Key, g => (IReadOnlyList<PromotionPurchaseHistoryOrder>)g.ToArray()));
            IReadOnlyList<PromotionPurchaseHistoryOrder> InScope(PromotionPurchaseHistoryCheckout checkout, Measure measure) =>
                measure.Seller is Guid owner
                    ? scopedOrders[checkout.CheckoutId].GetValueOrDefault(owner) ?? []
                    : checkout.Orders;

            // Only amount predicates need refund and FX facts. Count/first-purchase remain independent.
            var amountMeasures = active.Where(x => x.Currency is not null).ToArray();
            var refundIds = new HashSet<Guid>();
            var fxKeys = new HashSet<HistoricalCurrencyRateKey>();
            foreach (var checkout in page.Checkouts)
            {
                var payment = verified[checkout.CheckoutId];
                if (payment?.Payment.CompletedAt is not DateTimeOffset at) continue;
                foreach (var measure in amountMeasures)
                {
                    if (!measure.Window.Includes(at)) continue;
                    var scoped = InScope(checkout, measure);
                    if (scoped.Count == 0) continue;
                    refundIds.UnionWith(scoped.Select(o => o.SellerOrderId));
                    if (checkout.Currency != measure.Currency)
                        fxKeys.Add(new(checkout.Currency, measure.Currency!, at));
                }
            }
            var (refundRows, refundUnknown) = await ReadRefundsAsync(refundIds, token);
            var returned = refundRows.ToLookup(x => x.SellerOrderId);
            var quotes = await ReadRatesAsync(fxKeys, token);

            foreach (var checkout in page.Checkouts)
            {
                var payment = verified[checkout.CheckoutId];
                foreach (var (measure, total) in totals)
                {
                    if (!total.Known) continue;
                    var scoped = InScope(checkout, measure);
                    if (scoped.Count == 0)
                    {
                        // The owner returned a checkout but its paid rows disappeared during its two reads.
                        if (checkout.Orders.Count == 0) total.Known = false;
                        continue;
                    }
                    if (payment?.Payment.CompletedAt is not DateTimeOffset paidAt)
                    {
                        total.Known = false;
                        continue;
                    }
                    if (!measure.Window.Includes(paidAt)) continue;
                    if (scoped.Any(o => o.Currency != checkout.Currency || !payment.ByOrder.ContainsKey(o.SellerOrderId)))
                    {
                        total.Known = false;
                        continue;
                    }
                    try
                    {
                        if (measure.Currency is null)
                        {
                            total.Count = checked(total.Count + (measure.Seller is null ? 1 : scoped.Count));
                            continue;
                        }
                        decimal factor = 1;
                        HistoricalCurrencyRateQuote? quote = null;
                        if (checkout.Currency != measure.Currency)
                        {
                            var key = new HistoricalCurrencyRateKey(checkout.Currency, measure.Currency, paidAt);
                            if (!quotes.TryGetValue(key, out quote) || !ValidRate(key, quote))
                            {
                                total.Known = false;
                                continue;
                            }
                            factor = quote.Rate;
                        }
                        foreach (var order in scoped)
                        {
                            var allocation = payment.ByOrder[order.SellerOrderId];
                            if (refundUnknown.Contains(order.SellerOrderId)
                                || !TryRefundAmounts(returned[order.SellerOrderId], checkout.CheckoutId,
                                    order, payment.Payment.PaymentId, paidAt, scope.At, out var refunded)
                                || CampaignHistoryWindow.Net(allocation.Amount, refunded, factor) is not decimal net)
                            {
                                total.Known = false;
                                break;
                            }
                            total.Amount += net;
                        }
                        if (total.Known && quote is not null) total.Rates.Add((quote.RateId, quote.Version));
                    }
                    catch (OverflowException) { total.Known = false; }
                }
            }
            cursor = page.Next;
        } while (cursor is not null && totals.Values.Any(x => x.Known));
    }

    private async Task<(IReadOnlyList<PromotionRefundHistoryRecord> Rows, IReadOnlySet<Guid> Unknown)>
        ReadRefundsAsync(IEnumerable<Guid> ids, CancellationToken token)
    {
        var rows = new List<PromotionRefundHistoryRecord>();
        var unknown = new HashSet<Guid>();
        foreach (var batch in ids.Chunk(200))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var result = await refunds.ReadAsync(batch, token);
                if (result.Any(x => !batch.Contains(x.SellerOrderId))) unknown.UnionWith(batch);
                else rows.AddRange(result);
            }
            catch (Exception ex) when (!token.IsCancellationRequested && OwnerUnavailable(ex)) { unknown.UnionWith(batch); }
        }
        // A repeated successful attempt across different cases is never counted twice.
        foreach (var duplicate in rows.Where(x => x.RefundAttemptId.HasValue).GroupBy(x => x.RefundAttemptId)
                     .Where(g => g.Count() != 1))
            unknown.UnionWith(duplicate.Select(x => x.SellerOrderId));
        foreach (var duplicate in rows.GroupBy(x => x.ReturnRequestId).Where(g => g.Count() != 1))
            unknown.UnionWith(duplicate.Select(x => x.SellerOrderId));
        return (rows, unknown);
    }

    private async Task<IReadOnlyDictionary<HistoricalCurrencyRateKey, HistoricalCurrencyRateQuote>> ReadRatesAsync(
        IEnumerable<HistoricalCurrencyRateKey> keys, CancellationToken token)
    {
        var output = new Dictionary<HistoricalCurrencyRateKey, HistoricalCurrencyRateQuote>();
        foreach (var batch in keys.Chunk(200))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var result = await rates.ResolveHistoricalRatesBatchAsync(batch, token);
                if (result.Keys.Any(x => !batch.Contains(x))) continue;
                foreach (var pair in result) if (ValidRate(pair.Key, pair.Value)) output.Add(pair.Key, pair.Value);
            }
            catch (Exception ex) when (!token.IsCancellationRequested && OwnerUnavailable(ex)) { /* Only dependent amounts become Unknown. */ }
        }
        return output;
    }

    internal static bool TryRefundAmounts(IEnumerable<PromotionRefundHistoryRecord> rows, Guid checkoutId,
        PromotionPurchaseHistoryOrder order, Guid paymentId, DateTimeOffset paidAt, DateTimeOffset before,
        out IReadOnlyList<decimal> amounts)
    {
        amounts = [];
        var list = new List<decimal>();
        var seenCases = new HashSet<Guid>();
        var seenAttempts = new HashSet<Guid>();
        foreach (var row in rows)
        {
            if (!row.Verified || row.ReturnRequestId == Guid.Empty || !seenCases.Add(row.ReturnRequestId)
                || row.RefundAttemptId is not Guid attempt || attempt == Guid.Empty || !seenAttempts.Add(attempt)
                || row.CheckoutId != checkoutId || row.SellerOrderId != order.SellerOrderId || row.SellerId != order.SellerId
                || row.PaymentId != paymentId || row.Currency != order.Currency || row.Amount is not > 0
                || row.CompletedAt is not DateTimeOffset at || at < paidAt)
                return false;
            if (at < before) list.Add(row.Amount.Value);
        }
        amounts = list;
        return true;
    }

    private static bool ValidPage(PromotionPurchaseHistoryPage page, PromotionPurchaseHistoryCursor? cursor, Guid[]? sellers)
    {
        if (page.Checkouts.Count > 100 || page.Next is not null
            && (page.Checkouts.Count == 0 || page.Next.CheckoutId != page.Checkouts[^1].CheckoutId)) return false;
        var previous = cursor?.CheckoutId;
        var orderIds = new HashSet<Guid>();
        foreach (var checkout in page.Checkouts)
        {
            if (checkout.CheckoutId == Guid.Empty || previous.HasValue && checkout.CheckoutId.CompareTo(previous.Value) <= 0
                || !IsCurrency(checkout.Currency)) return false;
            previous = checkout.CheckoutId;
            if (checkout.Orders.Any(x => x.SellerOrderId == Guid.Empty || !orderIds.Add(x.SellerOrderId)
                || x.SellerId == Guid.Empty || sellers is not null && !sellers.Contains(x.SellerId))) return false;
        }
        return true;
    }

    private static bool ValidPayment(PromotionPurchaseHistoryCheckout checkout, PromotionPaymentHistoryRecord? payment) =>
        payment is not null && payment.CheckoutId == checkout.CheckoutId && payment.PaymentId != Guid.Empty
        && payment.CompletedAt is not null && payment.CompletedAt != default(DateTimeOffset)
        && payment.Currency == checkout.Currency && payment.AllocationsComplete
        && payment.Allocations.Select(x => x.SellerOrderId).Distinct().Count() == payment.Allocations.Count
        && payment.Allocations.Select(x => x.AllocationId).Distinct().Count() == payment.Allocations.Count
        && payment.Allocations.All(x => x.SellerOrderId != Guid.Empty && x.AllocationId != Guid.Empty
            && x.Currency == checkout.Currency && x.Amount > 0);

    internal static bool ValidRate(HistoricalCurrencyRateKey key, HistoricalCurrencyRateQuote? value) =>
        value is not null && value.Key == key && value.RateId != Guid.Empty && value.Version > 0
        && value.Rate > 0 && value.ValidFrom <= key.At && (value.ValidTo is null || key.At < value.ValidTo);

    private static bool IsCurrency(string? value) => value is not null && CurrencyCode.TryParse(value, out var code, out _) && code.Value == value;
    private static TimeZoneInfo? ResolveZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException) { return null; }
        catch (InvalidTimeZoneException) { return null; }
    }

    private static bool OwnerUnavailable(Exception ex) => ex is ContractOperationException or SemanticException or TimeoutException or DbException;
}
