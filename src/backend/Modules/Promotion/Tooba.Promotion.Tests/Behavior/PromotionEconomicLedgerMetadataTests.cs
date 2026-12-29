using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

/// <summary>Offline tests only; the live PostgreSQL V08 concurrency suite is a separate gate.</summary>
public sealed class PromotionEconomicLedgerMetadataTests
{
    private static readonly Type[] EconomicTypes =
    [
        typeof(CampaignEconomicGenerationRow), typeof(CampaignCapacityDefinitionRow), typeof(CampaignEconomicPublicationRow),
        typeof(CampaignEconomicStateRow), typeof(PromotionClaimRow), typeof(PromotionClaimCampaignRow),
        typeof(PromotionClaimAllocationRow), typeof(PromotionCapacityRow), typeof(PromotionClaimDemandRow),
        typeof(PromotionCapacityMovementRow), typeof(PromotionOperationReceiptRow)
    ];

    [Fact]
    public void Economic_schema_matches_frozen_model()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var actual = db.GetService<IDesignTimeModel>().Model;
        var snapshot = db.GetService<IModelRuntimeInitializer>().Initialize(
            db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model, designTime: true);
        foreach (var type in EconomicTypes)
        {
            var runtime = actual.FindEntityType(type.FullName!)!;
            var frozen = snapshot.FindEntityType(type.FullName!)!;
            Assert.NotNull(runtime);
            Assert.NotNull(frozen);
            Assert.Equal(Describe(runtime), Describe(frozen));
        }
    }

    [Fact]
    public void M1_is_additive_no_historical_admission_and_downgrade_is_guarded()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261227110000_CampaignRewardSnapshots";
        const string next = "20261229120000_PromotionEconomicLedger";
        var up = migrator.GenerateScript(previous, next);
        Assert.Contains("CREATE TABLE promotion.promotion_generation ", up);
        Assert.Contains("CREATE TABLE promotion.campaign_capacity_definitions ", up);
        Assert.Contains("CREATE TABLE promotion.campaign_publications ", up);
        Assert.Contains("CREATE TABLE promotion.campaign_execution_state ", up);
        Assert.Contains("CREATE TABLE promotion.promotion_claims ", up);
        Assert.Contains("CREATE TABLE promotion.promotion_claim_campaigns ", up);
        Assert.Contains("CREATE TABLE promotion.promotion_claim_allocations ", up);
        Assert.Contains("CREATE TABLE promotion.promotion_capacity ", up);
        Assert.Contains("CREATE TABLE promotion.promotion_claim_demands ", up);
        Assert.Contains("CREATE TABLE promotion.promotion_capacity_movements ", up);
        Assert.Contains("CREATE TABLE promotion.promotion_operation_receipts ", up);
        Assert.Contains("INSERT INTO promotion.promotion_generation (id, version) VALUES (1, 1)", up);
        Assert.DoesNotContain("INSERT INTO promotion.promotion_claims", up);
        Assert.DoesNotContain("INSERT INTO promotion.campaign_publications", up);
        Assert.DoesNotContain("DROP TABLE", up);
        Assert.Contains("FOR UPDATE NOWAIT", up);
        Assert.Contains("40001", up);
        Assert.Contains("trg_economic_no_truncate", up);
        Assert.Contains("ix_pclaim_expiry", up);
        Assert.Contains("numeric(38,0)", up);
        Assert.Contains("Cannot downgrade while economic publication or claim evidence exists",
            migrator.GenerateScript(next, previous));
    }

    private static string[] Describe(IEntityType entity)
    {
        var lines = new List<string> { $"table:{entity.GetSchema()}.{entity.GetTableName()}" };
        foreach (var p in entity.GetProperties())
            lines.Add($"column:{p.GetColumnName()}:{p.GetColumnType()}:{p.IsNullable}:{p.IsConcurrencyToken}");
        foreach (var key in entity.GetKeys())
            lines.Add($"key:{key.GetName()}:{string.Join(",", key.Properties.Select(p => p.GetColumnName()))}");
        foreach (var fk in entity.GetForeignKeys())
            lines.Add($"fk:{fk.GetConstraintName()}:{string.Join(",", fk.Properties.Select(p => p.GetColumnName()))}:{fk.PrincipalEntityType.GetTableName()}:{fk.DeleteBehavior}");
        foreach (var index in entity.GetIndexes())
            lines.Add($"index:{index.GetDatabaseName()}:{index.IsUnique}:{index.GetFilter()}:{string.Join(",", index.Properties.Select(p => p.GetColumnName()))}");
        foreach (var check in entity.GetCheckConstraints())
            lines.Add($"check:{check.Name}:{check.Sql}");
        return lines.OrderBy(x => x, StringComparer.Ordinal).ToArray();
    }
}
