using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.PurchaseVerification;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Payment.Contracts.Settlement;
using Tooba.Payment.Infrastructure.Persistence;
using Tooba.Persistence;
using Tooba.Returns.Contracts.History;
using Tooba.Returns.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Xunit;
using Xunit.Abstractions;

namespace Tooba.Host.Tests;

[Collection("PostgresSerial")]
public sealed class PurchaseHistoryPostgresTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task S12_Purchase_history_readers_use_real_Postgres_and_bound_explain_plans(bool marketplace)
    {
        Skip.If(Environment.GetEnvironmentVariable("TOOBA_S12_POSTGRES_OPT_IN") != "CONFIRMED_DEV",
            "Requires owner-approved rollback-only S12 DEV fixture.");
        Assert.Equal("1", Environment.GetEnvironmentVariable("TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP"));
        Assert.NotEqual("1", Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH"));
        var dbName = marketplace ? "tooba_marketplace" : "tooba_alpha";
        var connectionString = await VerifyTargetAsync(dbName);
        var market = Env("TOOBA_S08_HTTP_MARKET");
        var otherMarket = market == "IR" ? "TR" : "IR";

        var buyer = Id(101);
        var otherBuyer = Id(102);
        var sellerA = Id(201);
        var sellerB = Id(202);
        var sellerC = Id(203);
        var excludedCart = Id(399);
        var c1 = Id(401);
        var c2 = Id(402);
        var c3 = Id(403);
        var c4 = Id(404);
        var c5 = Id(405);
        var c6 = Id(406);
        var c7 = Id(407);
        var c8 = Id(408);
        var c9 = Id(409);
        var c10 = Id(410);
        var o1A = Id(501);
        var o1B = Id(502);
        var o2A = Id(503);
        var o3C = Id(504);
        var o4A = Id(505);
        var o5A = Id(506);
        var o6A = Id(507);
        var o7A = Id(508);
        var o8A = Id(509);
        var o9A = Id(510);
        var o10A = Id(511);
        var o10B = Id(512);
        var p1 = Id(601);
        var p2 = Id(602);
        var pZero = Id(603);
        var pFail = Id(604);
        var p3 = Id(605);
        var a1A = Id(701);
        var a1B = Id(702);
        var a2A = Id(703);
        var a3A = Id(704);
        var a3B = Id(705);
        var r1 = Id(801);
        var r2 = Id(802);
        var r3 = Id(803);
        var r4 = Id(804);
        var r5 = Id(805);
        var r6 = Id(806);
        var ra1 = Id(901);
        var ra3 = Id(902);
        var ra4A = Id(903);
        var ra4B = Id(904);
        var ra5 = Id(905);
        var ra6 = Id(906);

        var now = DateTimeOffset.UtcNow;
        var before = now.AddMinutes(1);

        await using var fixtureConnection = new NpgsqlConnection(connectionString);
        await using var factory = new HistoryFactory(marketplace, connectionString);
        await using var scope = factory.Services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        provider.GetRequiredService<ICommerceContextAssigner>().Assign(marketplace
            ? new CommerceContext(new EditionContext(ToobaEdition.Marketplace, "s12-history"), null,
                new ConnectionReference("marketplace"), "s12-history")
            : OutboxTestContextFactory.SingleStore("store-alpha", "tenant-alpha", "s12-history"));
        provider.GetRequiredService<IStoreCommerceContextAssigner>().Assign(
            new StoreCommerceContext(market, "IRR", "Marketplace") { AllowedMarkets = [market] });

        var orderDb = provider.GetRequiredService<OrderDbContext>();
        var paymentDb = provider.GetRequiredService<PaymentDbContext>();
        var returnsDb = provider.GetRequiredService<ReturnsDbContext>();
        var orderReader = provider.GetRequiredService<IPromotionPurchaseHistoryReader>();
        var paymentReader = provider.GetRequiredService<IPromotionPaymentHistoryReader>();
        var refundReader = provider.GetRequiredService<IPromotionRefundHistoryReader>();
        using var observed = new HistorySqlCapture(orderDb, paymentDb, returnsDb);

        orderDb.Database.SetDbConnection(fixtureConnection, contextOwnsConnection: false);
        paymentDb.Database.SetDbConnection(fixtureConnection, contextOwnsConnection: false);
        returnsDb.Database.SetDbConnection(fixtureConnection, contextOwnsConnection: false);
        await fixtureConnection.OpenAsync();
        await using var tx = (NpgsqlTransaction)await fixtureConnection.BeginTransactionAsync();
        try
        {
            await orderDb.Database.UseTransactionAsync(tx);
            await paymentDb.Database.UseTransactionAsync(tx);
            await returnsDb.Database.UseTransactionAsync(tx);

            await InsertCheckoutAsync(orderDb, c1, buyer, market, "OnlinePurchase", Id(301), now.AddMinutes(-20));
            await InsertCheckoutAsync(orderDb, c2, buyer, market, "OnlinePurchase", Id(302), now.AddMinutes(-19));
            await InsertCheckoutAsync(orderDb, c3, buyer, market, "OnlinePurchase", Id(303), now.AddMinutes(-18));
            await InsertCheckoutAsync(orderDb, c4, buyer, market, "OnlinePurchase", Id(304), now.AddMinutes(-17));
            await InsertCheckoutAsync(orderDb, c5, buyer, otherMarket, "OnlinePurchase", Id(305), now.AddMinutes(-16));
            await InsertCheckoutAsync(orderDb, c6, otherBuyer, market, "OnlinePurchase", Id(306), now.AddMinutes(-15));
            await InsertCheckoutAsync(orderDb, c7, buyer, market, "RequestToReserve", Id(307), now.AddMinutes(-14));
            await InsertCheckoutAsync(orderDb, c8, buyer, market, "OnlinePurchase", Id(308), before);
            await InsertCheckoutAsync(orderDb, c9, buyer, market, "OnlinePurchase", excludedCart, now.AddMinutes(-12));
            await InsertCheckoutAsync(orderDb, c10, buyer, market, "OnlinePurchase", Id(310), now.AddMinutes(-10));

            await InsertSellerOrderAsync(orderDb, o1A, c1, sellerA, "Paid", 100m);
            await InsertSellerOrderAsync(orderDb, o1B, c1, sellerB, "Paid", 50m);
            await InsertSellerOrderAsync(orderDb, o2A, c2, sellerA, "Paid", 30m);
            await InsertSellerOrderAsync(orderDb, o3C, c3, sellerC, "Paid", 20m);
            await InsertSellerOrderAsync(orderDb, o4A, c4, sellerA, "Cancelled", 10m);
            await InsertSellerOrderAsync(orderDb, o5A, c5, sellerA, "Paid", 10m);
            await InsertSellerOrderAsync(orderDb, o6A, c6, sellerA, "Paid", 10m);
            await InsertSellerOrderAsync(orderDb, o7A, c7, sellerA, "Paid", 10m);
            await InsertSellerOrderAsync(orderDb, o8A, c8, sellerA, "Paid", 10m);
            await InsertSellerOrderAsync(orderDb, o9A, c9, sellerA, "Paid", 10m);
            await InsertSellerOrderAsync(orderDb, o10A, c10, sellerA, "Paid", 60m);
            await InsertSellerOrderAsync(orderDb, o10B, c10, sellerB, "Paid", 40m);

            await InsertPaymentAsync(paymentDb, p1, c1, 150m, "Succeeded", now.AddMinutes(-20), now.AddMinutes(-19));
            await InsertPaymentAsync(paymentDb, p2, c2, 30m, "Succeeded", now.AddMinutes(-19), now.AddMinutes(-18));
            await InsertPaymentAsync(paymentDb, pZero, c2, 25m, "Succeeded", now.AddMinutes(-18), now.AddMinutes(-17));
            await InsertPaymentAsync(paymentDb, pFail, c10, 70m, "Failed", now.AddMinutes(-11), now.AddMinutes(-10));
            await InsertPaymentAsync(paymentDb, p3, c10, 100m, "Succeeded", now.AddMinutes(-10), now.AddMinutes(-9));
            await InsertAllocationAsync(paymentDb, a1A, p1, o1A, 100m);
            await InsertAllocationAsync(paymentDb, a1B, p1, o1B, 50m);
            await InsertAllocationAsync(paymentDb, a2A, p2, o2A, 30m);
            await InsertAllocationAsync(paymentDb, a3A, p3, o10A, 60m);
            await InsertAllocationAsync(paymentDb, a3B, p3, o10B, 40m);

            await InsertReturnAsync(returnsDb, r1, c1, o1A, sellerA, buyer, p1, 20m,
                "Completed", now.AddMinutes(-8));
            await InsertReturnAsync(returnsDb, r2, c1, o1B, sellerB, buyer, p1, 10m,
                "Completed", now.AddMinutes(-8));
            await InsertReturnAsync(returnsDb, r3, c2, o2A, sellerA, buyer, p2, 10m,
                "Approved", now.AddMinutes(-8));
            await InsertReturnAsync(returnsDb, r4, c10, o10A, sellerA, buyer, p3, 30m,
                "Completed", now.AddMinutes(-8));
            await InsertReturnAsync(returnsDb, r5, c10, o10B, sellerB, buyer, p3, 40m,
                "Completed", now.AddMinutes(-8));
            await InsertReturnAsync(returnsDb, r6, c3, o3C, sellerC, buyer, p1, 5m,
                "Completed", now.AddMinutes(-8));
            await InsertRefundAttemptAsync(returnsDb, ra1, r1, p1, 20m, "Succeeded", now.AddMinutes(-7));
            await InsertRefundAttemptAsync(returnsDb, ra3, r3, p2, 10m, "Succeeded", now.AddMinutes(-7));
            await InsertRefundAttemptAsync(returnsDb, ra4A, r4, p3, 30m, "Succeeded", now.AddMinutes(-7));
            await InsertRefundAttemptAsync(returnsDb, ra4B, r4, p3, 30m, "Succeeded", now.AddMinutes(-6));
            await InsertRefundAttemptAsync(returnsDb, ra5, r5, p3, 40m, "Failed", now.AddMinutes(-7));
            await InsertRefundAttemptAsync(returnsDb, ra6, r6, p1, 5m, "Succeeded", now.AddMinutes(-7));

            var page = await orderReader.ReadPageAsync(new PromotionPurchaseHistoryQuery(
                buyer, market, excludedCart, before, new[] { sellerA, sellerB },
                new PromotionPurchaseHistoryCursor(c1)), default);
            Assert.Null(page.Next);
            Assert.Equal(new[] { c2, c10 }, page.Checkouts.Select(x => x.CheckoutId).ToArray());
            Assert.Equal("IRR", page.Checkouts[0].Currency);
            var c2Order = Assert.Single(page.Checkouts[0].Orders);
            Assert.Equal(o2A, c2Order.SellerOrderId);
            Assert.Equal(sellerA, c2Order.SellerId);
            Assert.Equal("IRR", c2Order.Currency);
            Assert.Equal(new[] { o10A, o10B }, page.Checkouts[1].Orders.Select(x => x.SellerOrderId).ToArray());
            Assert.Equal(new[] { sellerA, sellerB }, page.Checkouts[1].Orders.Select(x => x.SellerId).ToArray());

            var payments = await paymentReader.ReadSuccessfulAsync(new[] { c1, c2, c10 }, default);
            Assert.Equal(4, payments.Count);
            var byPayment = payments.ToDictionary(x => x.PaymentId);
            Assert.True(byPayment[p1].AllocationsComplete);
            Assert.Equal(new[] { a1A, a1B }, byPayment[p1].Allocations
                .OrderBy(x => x.AllocationId).Select(x => x.AllocationId).ToArray());
            Assert.Equal(150m, byPayment[p1].Allocations.Sum(x => x.Amount));
            Assert.True(byPayment[p2].AllocationsComplete);
            Assert.Equal(30m, Assert.Single(byPayment[p2].Allocations).Amount);
            Assert.False(byPayment[pZero].AllocationsComplete);
            Assert.Empty(byPayment[pZero].Allocations);
            Assert.True(byPayment[p3].AllocationsComplete);
            Assert.Equal(new[] { o10A, o10B }, byPayment[p3].Allocations
                .OrderBy(x => x.SellerOrderId).Select(x => x.SellerOrderId).ToArray());
            Assert.Equal(100m, byPayment[p3].Allocations.Sum(x => x.Amount));
            Assert.False(byPayment.ContainsKey(pFail));

            var refunds = await refundReader.ReadAsync(new[] { o1A, o1B, o2A, o10A, o10B }, default);
            Assert.Equal(5, refunds.Count);
            var byReturn = refunds.ToDictionary(x => x.ReturnRequestId);
            Assert.True(byReturn[r1].Verified);
            Assert.Equal(ra1, byReturn[r1].RefundAttemptId);
            Assert.Equal(20m, byReturn[r1].Amount);
            Assert.NotNull(byReturn[r1].CompletedAt);
            Assert.Equal(c1, byReturn[r1].CheckoutId);
            Assert.Equal(o1A, byReturn[r1].SellerOrderId);
            Assert.Equal(sellerA, byReturn[r1].SellerId);
            Assert.Equal(p1, byReturn[r1].PaymentId);
            Assert.False(byReturn[r2].Verified);
            Assert.Null(byReturn[r2].RefundAttemptId);
            Assert.Null(byReturn[r2].Amount);
            Assert.False(byReturn[r3].Verified);
            Assert.Equal(ra3, byReturn[r3].RefundAttemptId);
            Assert.False(byReturn[r4].Verified);
            Assert.Null(byReturn[r4].RefundAttemptId);
            Assert.Null(byReturn[r4].Amount);
            Assert.False(byReturn[r5].Verified);
            Assert.Null(byReturn[r5].RefundAttemptId);
            Assert.Null(byReturn[r5].Amount);
            Assert.False(byReturn.ContainsKey(r6));

            await observed.ExplainAsync(fixtureConnection, tx, dbName, output);
        }
        finally
        {
            try { await tx.RollbackAsync(); }
            finally
            {
                await orderDb.Database.UseTransactionAsync(null);
                await paymentDb.Database.UseTransactionAsync(null);
                await returnsDb.Database.UseTransactionAsync(null);
            }
        }

        await using (var verifyOrder = Db<OrderDbContext>(connectionString, OrderDbContext.Schema, x => new(x)))
        {
            Assert.False(await verifyOrder.Checkouts.AnyAsync(x => x.CheckoutId == c1 || x.CheckoutId == c10));
            Assert.False(await verifyOrder.SellerOrders.AnyAsync(x => x.SellerOrderId == o1A || x.SellerOrderId == o10B));
        }
        await using (var verifyPayment = Db<PaymentDbContext>(connectionString, PaymentDbContext.Schema, x => new(x)))
        {
            Assert.False(await verifyPayment.Payments.AnyAsync(x => x.PaymentId == p1 || x.PaymentId == pZero));
            Assert.False(await verifyPayment.Allocations.AnyAsync(x => x.AllocationId == a1A || x.AllocationId == a3B));
        }
        await using (var verifyReturns = Db<ReturnsDbContext>(connectionString, ReturnsDbContext.Schema, x => new(x)))
        {
            Assert.False(await verifyReturns.ReturnRequests.AnyAsync(x => x.ReturnRequestId == r1 || x.ReturnRequestId == r4));
            Assert.False(await verifyReturns.RefundAttempts.AnyAsync(x => x.RefundAttemptId == ra1 || x.RefundAttemptId == ra4A));
        }
        output.WriteLine($"S12 {dbName}: purchase-history readers and bound EXPLAIN verified; fixture rollback verified.");
    }

    private sealed class HistorySqlCapture : IObserver<DiagnosticListener>,
        IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly DbContext order;
        private readonly DbContext payment;
        private readonly DbContext returns;
        private readonly IDisposable all;
        private readonly List<IDisposable> listeners = [];
        private readonly Dictionary<string, (string Sql, NpgsqlParameter[] Parameters)> statements = new();

        public HistorySqlCapture(DbContext order, DbContext payment, DbContext returns)
        {
            this.order = order;
            this.payment = payment;
            this.returns = returns;
            all = DiagnosticListener.AllListeners.Subscribe(this);
        }

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == "Microsoft.EntityFrameworkCore")
                listeners.Add(listener.Subscribe(this));
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Value is not CommandExecutedEventData executed) return;
            var key = ReferenceEquals(executed.Context, order) ? "order"
                : ReferenceEquals(executed.Context, payment) ? "payment"
                : ReferenceEquals(executed.Context, returns) ? "returns" : null;
            if (key is null || executed.Command is not NpgsqlCommand command) return;
            var sql = command.CommandText;
            if (!sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)) return;
            var matches = key switch
            {
                "order" => sql.Contains("seller_orders", StringComparison.Ordinal)
                    && sql.Contains("checkouts", StringComparison.Ordinal),
                "payment" => sql.Contains("payments", StringComparison.Ordinal)
                    && sql.Contains("allocations", StringComparison.Ordinal),
                _ => sql.Contains("return_requests", StringComparison.Ordinal)
                    && sql.Contains("refund_attempts", StringComparison.Ordinal),
            };
            if (!matches) return;
            statements[key] = (sql, command.Parameters.Cast<NpgsqlParameter>()
                .Select(p => new NpgsqlParameter(p.ParameterName, p.NpgsqlDbType) { Value = p.Value }).ToArray());
        }

        public async Task ExplainAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
            string database, ITestOutputHelper output)
        {
            Assert.Equal(3, statements.Count);
            Assert.True(statements.TryGetValue("order", out var orderStatement));
            Assert.Contains("seller_party_id", orderStatement.Sql);
            Assert.Contains("placed_by_user_id", orderStatement.Sql);
            Assert.True(statements.TryGetValue("payment", out var paymentStatement));
            Assert.True(paymentStatement.Sql.Contains("LEFT JOIN", StringComparison.OrdinalIgnoreCase));
            Assert.True(statements.TryGetValue("returns", out var returnsStatement));
            Assert.True(returnsStatement.Sql.Contains("LEFT JOIN", StringComparison.OrdinalIgnoreCase));
            foreach (var key in new[] { "order", "payment", "returns" })
            {
                var statement = statements[key];
                output.WriteLine($"S12 {database} {key} SQL: {statement.Sql}");
                await using var explain = new NpgsqlCommand("EXPLAIN (ANALYZE, BUFFERS) " + statement.Sql,
                    connection, transaction);
                foreach (var parameter in statement.Parameters)
                    explain.Parameters.Add(new NpgsqlParameter(parameter.ParameterName, parameter.NpgsqlDbType)
                    { Value = parameter.Value });
                await using var rows = await explain.ExecuteReaderAsync();
                while (await rows.ReadAsync())
                    output.WriteLine($"S12 {database} {key} plan: {rows.GetString(0)}");
            }
        }

        public void OnCompleted() { }
        public void OnError(Exception error) { }
        public void Dispose()
        {
            all.Dispose();
            foreach (var listener in listeners) listener.Dispose();
        }
    }

    private static async Task InsertCheckoutAsync(DbContext db, Guid id, Guid buyer, string market, string mode,
        Guid cart, DateTimeOffset submitted)
    {
        var createdAt = submitted.AddMinutes(-1);
        var key = "s12-c-" + id.ToString("N");
        var currency = "IRR";
        var channel = "Marketplace";
        var rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "order".checkouts
                (checkout_id, idempotency_key, cart_id, mode, placed_by_user_id, market, currency, channel,
                 created_at, submitted_at)
            VALUES ({id}, {key}, {cart}, {mode}, {buyer}, {market}, {currency}, {channel}, {createdAt}, {submitted})
            """);
        Assert.Equal(1, rows);
    }

    private static async Task InsertSellerOrderAsync(DbContext db, Guid id, Guid checkoutId,
        Guid seller, string status, decimal amount)
    {
        var orderNumber = "S12H-" + id.ToString("N")[^16..];
        var zero = 0m;
        var currency = "IRR";
        var rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "order".seller_orders
                (seller_order_id, checkout_id, order_number, seller_party_id, status,
                 subtotal_snapshot, tax_snapshot, discount_snapshot, grand_total_snapshot, currency)
            VALUES ({id}, {checkoutId}, {orderNumber}, {seller}, {status}, {amount}, {zero}, {zero}, {amount}, {currency})
            """);
        Assert.Equal(1, rows);
    }

    private static async Task InsertPaymentAsync(DbContext db, Guid id, Guid checkoutId, decimal amount,
        string status, DateTimeOffset createdAt, DateTimeOffset completedAt)
    {
        var currency = "IRR";
        var provider = "gateway";
        var key = "s12-p-" + id.ToString("N");
        var rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO payment.payments
                (payment_id, checkout_id, amount, currency, status, provider_code, idempotency_key,
                 created_at, updated_at, completed_at)
            VALUES ({id}, {checkoutId}, {amount}, {currency}, {status}, {provider}, {key},
                {createdAt}, {createdAt}, {completedAt})
            """);
        Assert.Equal(1, rows);
    }

    private static async Task InsertAllocationAsync(DbContext db, Guid id, Guid paymentId,
        Guid sellerOrderId, decimal amount)
    {
        var currency = "IRR";
        var kind = "SellerOrder";
        var rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO payment.allocations
                (allocation_id, payment_id, seller_order_id, allocated_amount, currency, target_kind)
            VALUES ({id}, {paymentId}, {sellerOrderId}, {amount}, {currency}, {kind})
            """);
        Assert.Equal(1, rows);
    }

    private static async Task InsertReturnAsync(DbContext db, Guid id, Guid checkoutId, Guid sellerOrderId,
        Guid seller, Guid buyer, Guid paymentId, decimal amount, string status, DateTimeOffset at)
    {
        var currency = "IRR";
        var key = "s12-r-" + id.ToString("N");
        var rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO returns.return_requests
                (return_request_id, seller_order_id, checkout_id, seller_party_id, requested_by_user_id,
                 idempotency_key, status, currency, refund_amount, approved_amount, payment_id,
                 created_at, updated_at)
            VALUES ({id}, {sellerOrderId}, {checkoutId}, {seller}, {buyer}, {key}, {status}, {currency},
                {amount}, {amount}, {paymentId}, {at}, {at})
            """);
        Assert.Equal(1, rows);
    }

    private static async Task InsertRefundAttemptAsync(DbContext db, Guid id, Guid returnRequestId,
        Guid paymentId, decimal amount, string status, DateTimeOffset at)
    {
        var currency = "IRR";
        var key = "s12-ra-" + id.ToString("N");
        var rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO returns.refund_attempts
                (refund_attempt_id, return_request_id, payment_id, amount, currency, status,
                 idempotency_key, created_at, completed_at)
            VALUES ({id}, {returnRequestId}, {paymentId}, {amount}, {currency}, {status}, {key}, {at}, {at})
            """);
        Assert.Equal(1, rows);
    }

    private static Guid Id(int suffix) => Guid.Parse($"5a120000-0000-4000-8000-{suffix:D12}");

    private static T Db<T>(string connection, string schema, Func<DbContextOptions<T>, T> create) where T : DbContext
    {
        var builder = new DbContextOptionsBuilder<T>();
        ToobaNpgsql.ConfigureModuleContext(builder, connection, schema, typeof(T));
        return create(builder.Options);
    }

    private static string Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value :
        throw new InvalidOperationException("Missing explicit DEV setting: " + name);

    private static async Task<string> VerifyTargetAsync(string database)
    {
        var prefix = database == "tooba_alpha" ? "TOOBA_S06_AUTH_ALPHA" : "TOOBA_S06_AUTH_MARKETPLACE";
        var cs = new NpgsqlConnectionStringBuilder(Env(prefix + "_CONNECTION"));
        Assert.Equal(database, cs.Database);
        Assert.Equal(int.Parse(Env("TOOBA_S06_AUTH_PG_PORT")), cs.Port);
        Assert.True(cs.Host is "127.0.0.1" or "localhost" or "::1");
        cs.Pooling = false;
        cs.ApplicationName = "tooba-s12-history-fixture";
        await using var connection = new NpgsqlConnection(cs.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT current_database(), current_setting('transaction_read_only'), system_identifier::text FROM pg_control_system()",
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(database, reader.GetString(0));
        Assert.Equal("off", reader.GetString(1));
        Assert.Equal(Env("TOOBA_S06_AUTH_PG_SYSTEM_ID"), reader.GetString(2));
        return cs.ConnectionString;
    }

    private sealed class HistoryFactory(bool marketplace, string connection) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(Environments.Development);
            builder.ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Tooba:Edition"] = marketplace ? "Marketplace" : "SingleStore",
                ["Tooba:DeploymentId"] = "s12-history",
                ["Tooba:Marketplace:ConnectionReference"] = "marketplace",
                ["Tooba:SingleStore:Tenants:0:TenantId"] = "store-alpha",
                ["Tooba:SingleStore:Tenants:0:Status"] = "Active",
                ["Tooba:SingleStore:Tenants:0:ConnectionReference"] = "tenant-alpha",
                ["Tooba:SingleStore:Tenants:0:Hosts:0"] = "alpha.localhost",
                ["Tooba:PostgreSQL:ConnectionReferences:" + (marketplace ? "marketplace" : "tenant-alpha")] = connection,
                ["Tooba:StoreCommerce:Market"] = Env("TOOBA_S08_HTTP_MARKET"),
                ["Tooba:StoreCommerce:AllowedMarkets:0"] = Env("TOOBA_S08_HTTP_MARKET"),
                ["Tooba:StoreCommerce:DefaultCurrency"] = "IRR",
                ["Tooba:StoreCommerce:SalesChannel"] = "Marketplace",
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:Market"] = Env("TOOBA_S08_HTTP_MARKET"),
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:AllowedMarkets:0"] = Env("TOOBA_S08_HTTP_MARKET"),
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:DefaultCurrency"] = "IRR",
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:SalesChannel"] = "Marketplace",
                ["Tooba:Authorization:Mode"] = "InMemory",
                ["Tooba:Authorization:ApplySchemaOnStartup"] = "false",
                ["Tooba:Outbox:Enabled"] = "false",
                ["Tooba:Messaging:Enabled"] = "false",
                ["Tooba:CartExpiry:Enabled"] = "false",
                ["Tooba:PaymentReconciliation:Enabled"] = "false",
                ["CustomerAudience:Bulk:Maintenance:Enabled"] = "false",
                ["Payment:Mode"] = "Sandbox"
            }));
            builder.ConfigureTestServices(services =>
            {
                foreach (var registration in services.Where(d => d.ServiceType == typeof(IHostedService)
                    && d.ImplementationType?.FullName != "Microsoft.AspNetCore.Hosting.GenericWebHostService").ToArray())
                    services.Remove(registration);
            });
        }
    }
}
