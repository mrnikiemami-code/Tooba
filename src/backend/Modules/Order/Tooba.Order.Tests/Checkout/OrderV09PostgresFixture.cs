using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Testcontainers.PostgreSql;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Persistence;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

/// <summary>Order owns separate disposable PostgreSQL databases. No configured DEV connection,
/// shared Promotion database or ambient multi-module transaction is accepted.</summary>
public sealed class OrderV09PostgresFixture : IAsyncLifetime
{
    internal bool Enabled => Environment.GetEnvironmentVariable("TOOBA_S14_V09_CONTAINER") == "CONFIRMED";
    private PostgreSqlContainer? marketplace;
    private PostgreSqlContainer? singleStore;

    public async Task InitializeAsync()
    {
        if (!Enabled) return;
        marketplace = Build("tooba_order_v09_marketplace");
        singleStore = Build("tooba_order_v09_single_store");
        try
        {
            await marketplace.StartAsync();
            await singleStore.StartAsync();
            foreach (var edition in new[] { true, false })
            {
                await using var db = CreateContext(edition);
                await db.Database.MigrateAsync();
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.Contains("20261229104000_OrderPromotionReserveOutcome", await db.Database.GetAppliedMigrationsAsync());
            }
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    private static PostgreSqlContainer Build(string dbName) => new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine").WithDatabase(dbName).WithUsername("tooba")
        .WithPassword(Guid.NewGuid().ToString("N")).Build();

    internal string Connection(bool marketplaceEdition) =>
        (marketplaceEdition ? marketplace : singleStore)?.GetConnectionString()
        ?? throw new InvalidOperationException("V09 Order requires its own started disposable PostgreSQL.");

    internal OrderDbContext CreateContext(bool marketplaceEdition, params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<OrderDbContext>();
        ToobaNpgsql.ConfigureModuleContext(options, Connection(marketplaceEdition), OrderDbContext.Schema, typeof(OrderDbContext));
        if (interceptors.Length > 0) options.AddInterceptors(interceptors);
        return new(options.Options);
    }

    public async Task DisposeAsync()
    {
        try
        {
            if (singleStore is { } single) { singleStore = null; await single.DisposeAsync(); }
        }
        finally
        {
            if (marketplace is { } multi) { marketplace = null; await multi.DisposeAsync(); }
        }
    }
}

[CollectionDefinition("OrderV09Postgres", DisableParallelization = true)]
public sealed class OrderV09PostgresCollection : ICollectionFixture<OrderV09PostgresFixture>;
