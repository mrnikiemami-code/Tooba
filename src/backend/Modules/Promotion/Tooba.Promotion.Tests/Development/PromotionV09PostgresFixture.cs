using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Testcontainers.PostgreSql;
using Tooba.Persistence;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Development;

/// <summary>Test-only isolated databases; never accepts a connection string from DEV, Host or the environment.
/// An explicit opt-in is required. If opted in, Docker/start/migration failures are test failures, not skips.
/// Containers are shared by one serial test collection, not started for every test; each test uses new stable operation identities.</summary>
public sealed class PromotionV09PostgresFixture : IAsyncLifetime
{
    internal const string OptIn = "TOOBA_S14_V09_CONTAINER";
    private PostgreSqlContainer? marketplace;
    private PostgreSqlContainer? singleStore;
    internal bool Enabled => Environment.GetEnvironmentVariable(OptIn) == "CONFIRMED";

    public async Task InitializeAsync()
    {
        if (!Enabled) return;
        marketplace = Build("tooba_s14_v09_marketplace");
        singleStore = Build("tooba_s14_v09_single_store");
        try
        {
            await marketplace.StartAsync();
            await singleStore.StartAsync();
            foreach (var isMarketplace in new[] { true, false })
            {
                await using var db = CreateContext(isMarketplace);
                // Apply the actual module migration chain to a NEW disposable database only.
                // EnsureCreated would omit the economic ledger's SQL triggers and is forbidden here.
                await db.Database.MigrateAsync();
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.Contains("20261229125000_PromotionAtomicReceiptFinalization", await db.Database.GetAppliedMigrationsAsync());
                Assert.Contains("20261229130000_PromotionScopedClaimExpiry", await db.Database.GetAppliedMigrationsAsync());
                Assert.Contains("20261229131000_PromotionReconciliationAdmissionStop", await db.Database.GetAppliedMigrationsAsync());
                Assert.Contains("20261229132000_PromotionScopedClaimNotifications", await db.Database.GetAppliedMigrationsAsync());
                Assert.Contains("20261229133000_PromotionProtectedCouponLedger", await db.Database.GetAppliedMigrationsAsync());
                Assert.Contains("20261229134000_PromotionCouponReconciliationIndex", await db.Database.GetAppliedMigrationsAsync());
                Assert.Contains("20261230100000_PromotionCouponSharedRateBoundary", await db.Database.GetAppliedMigrationsAsync());
                Assert.Contains("20270101020000_PromotionClaimAllocationManifest", await db.Database.GetAppliedMigrationsAsync());
            }
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    private static PostgreSqlContainer Build(string name) => new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase(name)
        .WithUsername("tooba")
        .WithPassword(Guid.NewGuid().ToString("N"))
        .Build();

    internal string Connection(bool isMarketplace) =>
        (isMarketplace ? marketplace : singleStore)?.GetConnectionString()
        ?? throw new InvalidOperationException("V09 requires its own started disposable PostgreSQL container.");

    internal PromotionDbContext CreateContext(bool isMarketplace, params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<PromotionDbContext>();
        ToobaNpgsql.ConfigureModuleContext(options, Connection(isMarketplace), PromotionDbContext.Schema,
            typeof(PromotionDbContext));
        if (interceptors.Length > 0) options.AddInterceptors(interceptors);
        return new(options.Options);
    }

    public async Task DisposeAsync()
    {
        try
        {
            if (singleStore is { } single)
            {
                singleStore = null;
                await single.DisposeAsync();
            }
        }
        finally
        {
            if (marketplace is { } multi)
            {
                marketplace = null;
                await multi.DisposeAsync();
            }
        }
    }
}

[CollectionDefinition("PromotionV09Postgres", DisableParallelization = true)]
public sealed class PromotionV09PostgresCollection : ICollectionFixture<PromotionV09PostgresFixture>;

