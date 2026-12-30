using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

/// <summary>Independent disposable Order databases only; never a configured DEV/shared database.</summary>
[Collection("OrderV09Postgres")]
public sealed class OrderPromotionRecoveryForwardFenceTests(OrderV09PostgresFixture fixture)
{
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Latest_migration_preserves_recovery_schema_on_downgrade(bool marketplace)
    {
        Skip.If(!fixture.Enabled, "V13 requires explicit disposable Testcontainers opt-in (TOOBA_S14_V09_CONTAINER=CONFIRMED).");
        await using var db = fixture.CreateContext(marketplace);
        const string migration = "20261230223000_OrderPromotionRecoveryForwardFence";
        Assert.Contains(migration, await db.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT 1 FROM pg_constraint c
                JOIN pg_class t ON t.oid = c.conrelid
                JOIN pg_namespace n ON n.oid = t.relnamespace
                WHERE n.nspname = 'order' AND t.relname = 'accepted_promotion_intents'
                AND c.conname = 'ck_order_promotion_compensation_binding' AND c.convalidated) AS "Value"
            """).SingleAsync());

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            db.GetService<IMigrator>().MigrateAsync("20261230222000_OrderPromotionPostCheckoutLateCompensation"));

        await using var fresh = fixture.CreateContext(marketplace);
        Assert.Contains(migration, await fresh.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await fresh.Database.GetPendingMigrationsAsync());
    }
}
