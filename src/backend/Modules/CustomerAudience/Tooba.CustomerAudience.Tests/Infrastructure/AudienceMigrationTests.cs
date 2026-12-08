using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Infrastructure;

public sealed class AudienceMigrationTests
{
    [Fact]
    public void Initial_migration_is_discoverable_and_frozen_snapshot_matches_actual_design_model()
    {
        using var db = new CustomerAudienceDbContextFactory().CreateDbContext([]);
        Assert.Equal(new[] { "20261208070532_InitialCustomerAudience" }, db.Database.GetMigrations().ToArray());
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public void Initial_script_contains_owned_tables_history_and_filtered_uniqueness()
    {
        using var db = new CustomerAudienceDbContextFactory().CreateDbContext([]);
        var sql = db.GetService<IMigrator>().GenerateScript();
        foreach (var expected in new[] { "customer_audience", "audience_masters", "audience_master_labels",
                     "audience_customer_states", "audience_assignment_periods", "__ef_migrations_history",
                     "ux_audience_current_level", "ux_audience_current_group", "fk_audience_period_master", "fk_audience_period_state" })
            Assert.Contains(expected, sql, StringComparison.Ordinal);
        Assert.DoesNotContain("CREATE DATABASE", sql, StringComparison.OrdinalIgnoreCase);
    }
}
