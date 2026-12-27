using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.PurchaseVerification;
using Tooba.Payment.Contracts.Settlement;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Returns.Contracts.History;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignHistoryFactSourceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(10);

    [Fact]
    public async Task Counts_distinct_checkout_and_seller_orders_independently_of_refund_or_missing_rate()
    {
        var owner = new Owners();
        var first = owner.Request("first_purchase");
        var seller = owner.Request("history_order_count", owner.SellerA);
        var platformAmount = owner.Request("history_purchase_amount");
        var sellerAmount = owner.Request("history_purchase_amount", owner.SellerA);
        var repeated = owner.Request("history_order_count", owner.SellerA);
        var requests = new[] { first, seller, platformAmount, sellerAmount, repeated };
        var results = await owner.Source.ReadAsync(requests, default);
        Assert.Equal(2, results[first.Key].History!.OrderCount);
        Assert.Equal(2, results[seller.Key].History!.OrderCount);
        Assert.Equal(2, results[repeated.Key].History!.OrderCount);
        Assert.Equal(520m, results[platformAmount.Key].History!.NetSpend);
        Assert.Equal(20m, results[sellerAmount.Key].History!.NetSpend);
        Assert.Equal(owner.RateId.ToString("D"), Assert.Single(results[platformAmount.Key].Versions!).Reference);
        Assert.Equal(2, owner.OrderCalls);
        Assert.Equal(2, owner.PaymentCalls);
        Assert.Equal(2, owner.RefundCalls);
        Assert.Equal(1, owner.RateCalls);

        owner.MissingRate = true;
        results = await owner.Source.ReadAsync(requests, default);
        Assert.Equal(2, results[seller.Key].History!.OrderCount);
        Assert.False(results.ContainsKey(platformAmount.Key));
        Assert.False(results.ContainsKey(sellerAmount.Key));
        owner.MissingRate = false;
        owner.DuplicateRefund = true;
        results = await owner.Source.ReadAsync(requests, default);
        Assert.Equal(2, results[first.Key].History!.OrderCount);
        Assert.False(results.ContainsKey(platformAmount.Key));
        Assert.False(results.ContainsKey(sellerAmount.Key));

        owner.Empty = true;
        var guest = first with { Key = new(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), first.Node.NodeId),
            BuyerUserId = null };
        results = await owner.Source.ReadAsync([first, platformAmount, guest], default);
        Assert.Equal(0, results[first.Key].History!.OrderCount);
        Assert.Equal(0m, results[platformAmount.Key].History!.NetSpend);
        Assert.False(results.ContainsKey(guest.Key));
    }

    [Fact]
    public async Task Unknown_platform_amount_does_not_keep_widening_remaining_seller_history()
    {
        var owner = new Owners { MissingRate = true };
        owner.ExpectedContinuationSeller = owner.SellerA;
        var platformAmount = owner.Request("history_purchase_amount");
        var sellerCount = owner.Request("history_order_count", owner.SellerA);
        var results = await owner.Source.ReadAsync([platformAmount, sellerCount], default);
        Assert.False(results.ContainsKey(platformAmount.Key));
        Assert.Equal(2, results[sellerCount.Key].History!.OrderCount);
        Assert.Equal(2, owner.OrderCalls);
        Assert.Equal(2, owner.PaymentCalls);
        Assert.Equal(1, owner.RefundCalls);
    }

    [Fact]
    public async Task Bounded_windows_only_load_refund_and_fx_for_verified_payments_inside_the_window()
    {
        var owner = new Owners();
        var count = owner.Request("history_order_count", days: 2);
        var amount = owner.Request("history_purchase_amount", days: 2);
        var result = await owner.Source.ReadAsync([count, amount], default);
        Assert.Equal(1, result[count.Key].History!.OrderCount);
        Assert.Equal(20m, result[amount.Key].History!.NetSpend);
        Assert.Equal(2, owner.OrderCalls); // Old submissions can have a later verified payment.
        Assert.Equal(2, owner.PaymentCalls);
        Assert.Equal(1, owner.RefundCalls);
        Assert.Equal(0, owner.RateCalls);
    }

    [Fact]
    public async Task Missing_scoped_allocation_does_not_trigger_refund_or_fx_queries()
    {
        var owner = new Owners { MissingSellerAllocation = true };
        var amount = owner.Request("history_purchase_amount");
        var result = await owner.Source.ReadAsync([amount], default);
        Assert.False(result.ContainsKey(amount.Key));
        Assert.Equal(1, owner.OrderCalls);
        Assert.Equal(1, owner.PaymentCalls);
        Assert.Equal(0, owner.RefundCalls);
        Assert.Equal(0, owner.RateCalls);
    }

    [Fact]
    public async Task Unproven_payment_is_unknown_even_for_a_bounded_window()
    {
        var owner = new Owners { MissingFirstPayment = true };
        var count = owner.Request("history_order_count", days: 2);
        var result = await owner.Source.ReadAsync([count], default);
        Assert.False(result.ContainsKey(count.Key));
        Assert.Equal(1, owner.OrderCalls);
        Assert.Equal(0, owner.RefundCalls);
        Assert.Equal(0, owner.RateCalls);
    }

    [Fact]
    public void Local_day_window_is_inclusive_by_date_and_exclusive_at_evaluation_instant()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("test-owner-zone", TimeSpan.FromHours(3), "Test", "Test");
        var now = new DateTimeOffset(2026, 12, 27, 0, 30, 0, TimeSpan.Zero);
        var window = CampaignHistoryWindow.Create("days", 1, null, null, now, zone)!;
        Assert.True(window.Includes(new DateTimeOffset(2026, 12, 26, 21, 0, 0, TimeSpan.Zero)));
        Assert.False(window.Includes(new DateTimeOffset(2026, 12, 26, 20, 59, 59, TimeSpan.Zero)));
        Assert.False(window.Includes(now));
        Assert.Null(CampaignHistoryWindow.Create("days", 1, null, null, now, null));
        Assert.Equal(0m, CampaignHistoryWindow.Net(100, [100m], 3));
        Assert.Null(CampaignHistoryWindow.Net(100, [101m], 3));
    }

    private sealed class Owners : ICurrentCommerceContext, ICurrentStoreCommerceContext, IPromotionPurchaseHistoryReader,
        IPromotionPaymentHistoryReader, IPromotionRefundHistoryReader, IHistoricalCurrencyRateReader
    {
        private static Guid Checkout1 => Guid.Parse("00000000-0000-0000-0000-000000000001");
        private static Guid Checkout2 => Guid.Parse("00000000-0000-0000-0000-000000000002");
        public Guid SellerA { get; } = Guid.NewGuid();
        private Guid SellerB { get; } = Guid.NewGuid();
        private Guid Buyer { get; } = Guid.NewGuid();
        private Guid OrderA { get; } = Guid.NewGuid();
        private Guid OrderB { get; } = Guid.NewGuid();
        private Guid OrderC { get; } = Guid.NewGuid();
        private Guid Payment1 { get; } = Guid.NewGuid();
        private Guid Payment2 { get; } = Guid.NewGuid();
        private Guid ReturnId { get; } = Guid.NewGuid();
        private Guid RefundId { get; } = Guid.NewGuid();
        public Guid RateId { get; } = Guid.NewGuid();
        public bool MissingRate, DuplicateRefund, Empty, MissingSellerAllocation, MissingFirstPayment;
        public Guid? ExpectedContinuationSeller;
        public int OrderCalls, PaymentCalls, RefundCalls, RateCalls;
        public CommerceContext? Current { get; } = new(new EditionContext(ToobaEdition.Marketplace, "test-market"),
            null, new ConnectionReference("market"), "test");
        StoreCommerceContext? ICurrentStoreCommerceContext.Current { get; } = new("IR", "IRR", "Marketplace") { TimeZoneId = "UTC" };
        public CampaignHistoryFactSource Source => new(this, this, this, this, this, this);

        public EligibilityFactRequest Request(string fact, Guid? seller = null, int? days = null)
        {
            var version = Guid.NewGuid();
            var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "all", Now);
            var operands = fact == "first_purchase"
                ? new PromotionScalarOperands(fact, "exists", SellerId: seller)
                : new PromotionScalarOperands(fact, "gte", SellerId: seller, Value: 1,
                    Currency: fact == "history_purchase_amount" ? "IRR" : null, HistoryWindow: days.HasValue ? "days" : "all",
                    WindowDays: days);
            var node = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, root, 0, operands, Now);
            return new(new(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), version), node.NodeId),
                Guid.NewGuid(), seller, Buyer, Current!, "IR", "IRR", "Marketplace", Now,
                false, null, null, node, new HashSet<Guid> { SellerA, SellerB }, []);
        }

        public Task<PromotionPurchaseHistoryPage> ReadPageAsync(PromotionPurchaseHistoryQuery query, CancellationToken token)
        {
            OrderCalls++;
            Assert.Equal(Buyer, query.BuyerUserId);
            Assert.Equal("IR", query.Market);
            if (query.After is not null && ExpectedContinuationSeller is Guid seller)
                Assert.Equal(seller, Assert.Single(query.SellerIds!));
            else
                Assert.Null(query.SellerIds); // A known platform-wide predicate requires one shared scan.
            if (Empty) return Task.FromResult(new PromotionPurchaseHistoryPage([], null));
            return Task.FromResult(query.After is null
                ? new PromotionPurchaseHistoryPage([new(Checkout1, "USD", [new(OrderA, SellerA, "USD"), new(OrderB, SellerB, "USD")])], new(Checkout1))
                : new PromotionPurchaseHistoryPage([new(Checkout2, "IRR", [new(OrderC, SellerA, "IRR")])], null));
        }

        public Task<IReadOnlyList<PromotionPaymentHistoryRecord>> ReadSuccessfulAsync(IReadOnlyCollection<Guid> ids, CancellationToken token)
        {
            PaymentCalls++;
            var first = Assert.Single(ids) == Checkout1;
            if (first && MissingFirstPayment) return Task.FromResult<IReadOnlyList<PromotionPaymentHistoryRecord>>([]);
            var payment = first
                ? new PromotionPaymentHistoryRecord(Checkout1, Payment1, Now.AddDays(-2), "USD", true,
                    MissingSellerAllocation ? [new(Guid.NewGuid(), OrderA, 100, "USD")]
                        : [new(Guid.NewGuid(), OrderA, 100, "USD"), new(Guid.NewGuid(), OrderB, 50, "USD")])
                : new PromotionPaymentHistoryRecord(Checkout2, Payment2, Now.AddDays(-1), "IRR", true,
                    [new(Guid.NewGuid(), OrderC, 20, "IRR")]);
            return Task.FromResult<IReadOnlyList<PromotionPaymentHistoryRecord>>([payment]);
        }

        public Task<IReadOnlyList<PromotionRefundHistoryRecord>> ReadAsync(IReadOnlyCollection<Guid> ids, CancellationToken token)
        {
            RefundCalls++;
            var one = new PromotionRefundHistoryRecord(ReturnId, Checkout1, OrderA, SellerA, Payment1, RefundId,
                100, "USD", Now.AddDays(-1), true);
            return Task.FromResult<IReadOnlyList<PromotionRefundHistoryRecord>>(
                ids.Contains(OrderA) ? DuplicateRefund ? [one, one] : [one] : []);
        }

        public Task<IReadOnlyDictionary<HistoricalCurrencyRateKey, HistoricalCurrencyRateQuote>> ResolveHistoricalRatesBatchAsync(
            IReadOnlyCollection<HistoricalCurrencyRateKey> keys, CancellationToken token)
        {
            RateCalls++;
            var key = Assert.Single(keys);
            Assert.Equal("USD", key.SourceCurrency);
            Assert.Equal("IRR", key.TargetCurrency);
            Assert.Equal(Now.AddDays(-2), key.At);
            return Task.FromResult<IReadOnlyDictionary<HistoricalCurrencyRateKey, HistoricalCurrencyRateQuote>>(
                MissingRate ? new Dictionary<HistoricalCurrencyRateKey, HistoricalCurrencyRateQuote>()
                    : new Dictionary<HistoricalCurrencyRateKey, HistoricalCurrencyRateQuote> { [key] = new(key, RateId, 1, 10, Now.AddDays(-10), null) });
        }
    }
}
