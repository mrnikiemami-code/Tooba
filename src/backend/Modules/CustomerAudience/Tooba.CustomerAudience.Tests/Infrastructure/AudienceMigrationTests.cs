using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.CustomerAudience.Infrastructure.Persistence.Migrations;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Infrastructure;

public sealed class AudienceMigrationTests
{
    [Fact]
    public void Initial_migration_is_discoverable_and_frozen_snapshot_matches_actual_design_model()
    {
        using var db = new CustomerAudienceDbContextFactory().CreateDbContext([]);
        Assert.Equal(new[] { "20261208070532_InitialCustomerAudience", "20261208080101_AddAudienceBulkOperations" }, db.Database.GetMigrations().ToArray());
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public void Initial_script_contains_owned_tables_history_and_filtered_uniqueness()
    {
        using var db = new CustomerAudienceDbContextFactory().CreateDbContext([]);
        var sql = db.GetService<IMigrator>().GenerateScript(toMigration: "20261208070532_InitialCustomerAudience");
        foreach (var expected in new[] { "customer_audience", "audience_masters", "audience_master_labels",
                     "audience_customer_states", "audience_assignment_periods", "__ef_migrations_history",
                     "ux_audience_current_level", "ux_audience_current_group", "fk_audience_period_master", "fk_audience_period_state" })
            Assert.Contains(expected, sql, StringComparison.Ordinal);
        Assert.DoesNotContain("CREATE DATABASE", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Hand_authored_operations_preserve_private_schema_and_exact_assignment_constraints()
    {
        var migration = new InitialCustomerAudience();
        var operations = migration.UpOperations;
        Assert.All(operations, operation => Assert.True(
            operation is EnsureSchemaOperation or CreateTableOperation or CreateIndexOperation,
            $"Unexpected initial migration operation: {operation.GetType().Name}"));
        Assert.Equal(CustomerAudienceDbContext.Schema, Assert.Single(operations.OfType<EnsureSchemaOperation>()).Name);

        var tables = operations.OfType<CreateTableOperation>().ToDictionary(table => table.Name);
        Assert.Equal(new[] { "audience_assignment_periods", "audience_customer_states", "audience_master_labels", "audience_masters" },
            tables.Keys.OrderBy(name => name, StringComparer.Ordinal).ToArray());
        Assert.All(tables.Values, table =>
        {
            Assert.Equal(CustomerAudienceDbContext.Schema, table.Schema);
            Assert.All(table.ForeignKeys, fk =>
            {
                Assert.Equal(CustomerAudienceDbContext.Schema, fk.PrincipalSchema);
                Assert.True(tables.ContainsKey(fk.PrincipalTable));
            });
        });

        var periods = tables["audience_assignment_periods"];
        Assert.Equal(2, periods.ForeignKeys.Count);
        var master = periods.ForeignKeys.Single(fk => fk.Name == "fk_audience_period_master");
        Assert.Equal("audience_masters", master.PrincipalTable);
        Assert.Equal(new[] { "reference_id", "tenant_key", "market", "seller_key", "kind" }, master.Columns);
        Assert.Equal(new[] { "id", "tenant_key", "market", "seller_key", "kind" }, master.PrincipalColumns);
        Assert.Equal(ReferentialAction.Restrict, master.OnDelete);
        var state = periods.ForeignKeys.Single(fk => fk.Name == "fk_audience_period_state");
        Assert.Equal("audience_customer_states", state.PrincipalTable);
        Assert.Equal(new[] { "tenant_key", "market", "seller_key", "customer_user_id" }, state.Columns);
        Assert.Equal(state.Columns, state.PrincipalColumns);
        Assert.Equal(ReferentialAction.Restrict, state.OnDelete);
        Assert.Contains(periods.CheckConstraints, check => check.Name == "ck_audience_period_end");

        var indexes = operations.OfType<CreateIndexOperation>().ToDictionary(index => index.Name);
        Assert.Equal(7, indexes.Count);
        Assert.All(indexes.Values, index =>
        {
            Assert.Equal(CustomerAudienceDbContext.Schema, index.Schema);
            Assert.True(tables.ContainsKey(index.Table));
        });
        var level = indexes["ux_audience_current_level"];
        Assert.Equal(periods.Name, level.Table);
        Assert.True(level.IsUnique);
        Assert.Equal("kind = 1 AND \"to\" IS NULL", level.Filter);
        Assert.Equal(new[] { "tenant_key", "market", "seller_key", "customer_user_id" }, level.Columns);
        var group = indexes["ux_audience_current_group"];
        Assert.Equal(periods.Name, group.Table);
        Assert.True(group.IsUnique);
        Assert.Equal("kind = 2 AND \"to\" IS NULL", group.Filter);
        Assert.Equal(new[] { "tenant_key", "market", "seller_key", "customer_user_id", "reference_id" }, group.Columns);

        var down = migration.DownOperations;
        Assert.All(down, operation => Assert.IsType<DropTableOperation>(operation));
        var drops = down.Cast<DropTableOperation>().ToArray();
        Assert.Equal(new[] { "audience_assignment_periods", "audience_master_labels", "audience_customer_states", "audience_masters" },
            drops.Select(drop => drop.Name).ToArray());
        Assert.All(drops, drop => Assert.Equal(CustomerAudienceDbContext.Schema, drop.Schema));
    }

    [Fact]
    public void Bulk_migration_is_additive_private_and_preserves_terminal_identity()
    {
        var migration = new AddAudienceBulkOperations();
        var tables = migration.UpOperations.OfType<CreateTableOperation>().ToDictionary(x => x.Name);
        Assert.Equal(2, tables.Count);
        Assert.All(tables.Values, table => Assert.Equal(CustomerAudienceDbContext.Schema, table.Schema));
        Assert.All(migration.UpOperations, op => Assert.True(op is CreateTableOperation or CreateIndexOperation));
        var operation = tables["audience_bulk_operations"];
        Assert.Equal(new[] { "operation_id" }, operation.PrimaryKey!.Columns);
        Assert.Contains(operation.CheckConstraints, x => x.Name == "ck_audience_bulk_lifecycle");
        var rows = tables["audience_bulk_rows"];
        Assert.Equal(new[] { "operation_id", "customer_user_id" }, rows.PrimaryKey!.Columns);
        var fk = Assert.Single(rows.ForeignKeys);
        Assert.Equal(CustomerAudienceDbContext.Schema, fk.PrincipalSchema);
        Assert.Equal(operation.Name, fk.PrincipalTable);
        Assert.Equal(ReferentialAction.Restrict, fk.OnDelete);
        Assert.Equal(new[] { "audience_bulk_rows", "audience_bulk_operations" },
            migration.DownOperations.Cast<DropTableOperation>().Select(x => x.Name).ToArray());
        using var db = new CustomerAudienceDbContextFactory().CreateDbContext([]);
        var sql = db.GetService<IMigrator>().GenerateScript("20261208070532_InitialCustomerAudience",
            "20261208080101_AddAudienceBulkOperations", MigrationsSqlGenerationOptions.Idempotent);
        Assert.Contains("audience_bulk_operations", sql, StringComparison.Ordinal);
        Assert.Contains("audience_bulk_rows", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("CREATE DATABASE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ALTER TABLE", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Initial_idempotent_script_has_module_local_history_and_migration_identity()
    {
        using var db = new CustomerAudienceDbContextFactory().CreateDbContext([]);
        var sql = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        Assert.Contains("20261208070532_InitialCustomerAudience", sql, StringComparison.Ordinal);
        Assert.Contains("customer_audience.__ef_migrations_history", sql.Replace("\"", ""), StringComparison.Ordinal);
        Assert.DoesNotContain("CREATE DATABASE", sql, StringComparison.OrdinalIgnoreCase);
    }
}
