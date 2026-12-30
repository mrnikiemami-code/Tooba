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
        typeof(CampaignEconomicStateRow), typeof(CampaignEconomicAdmissionProofRow), typeof(CampaignEconomicPolicyRevocationRow), typeof(PromotionClaimRow), typeof(PromotionClaimCampaignRow),
        typeof(PromotionClaimAllocationRow), typeof(PromotionCapacityRow), typeof(PromotionClaimDemandRow),
        typeof(PromotionCapacityMovementRow), typeof(PromotionOperationReceiptRow), typeof(PromotionReconciliationStopRow)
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

    [Fact]
    public void M1_followup_routes_closure_through_existing_outbox_without_backfill()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261229120000_PromotionEconomicLedger";
        const string next = "20261229121000_PromotionEconomicPublicationRouting";
        var up = migrator.GenerateScript(previous, next);
        Assert.Contains("ck_cpub_owner_route", up);
        Assert.Contains("Existing economic admission requires approved owner reconciliation", up);
        Assert.Contains("REFERENCING OLD TABLE AS old_state NEW TABLE AS new_state", up);
        Assert.Contains("INSERT INTO promotion.outbox_messages", up);
        Assert.Contains("promotion.economic-state.changed.v1", up);
        Assert.Contains("p.tenant_id, p.deployment_id, p.edition", up);
        Assert.Contains("o.admission_open AND NOT n.admission_open", up);
        Assert.Contains("trg_economic_state_fence", up);
        Assert.DoesNotContain("UPDATE promotion.campaign_publications", up);
        Assert.DoesNotContain("DELETE FROM promotion.", up);
        Assert.Contains("Cannot downgrade while scoped economic publication evidence exists",
            migrator.GenerateScript(next, previous));
    }

    [Fact]
    public void Admission_proofs_are_append_only_required_at_commit_and_never_backfilled()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261229121000_PromotionEconomicPublicationRouting";
        const string next = "20261229122000_PromotionEconomicAdmissionProofs";
        var up = migrator.GenerateScript(previous, next);
        Assert.Contains("CREATE TABLE promotion.campaign_economic_admission_proofs", up);
        Assert.Contains("DEFERRABLE INITIALLY DEFERRED", up);
        Assert.Contains("p.evidence_hash = NEW.admission_evidence_hash", up);
        Assert.Contains("trg_economic_proof_immutable", up);
        Assert.Contains("trg_economic_proof_no_truncate", up);
        Assert.DoesNotContain("INSERT INTO promotion.campaign_economic_admission_proofs", up);
        Assert.Contains("Cannot downgrade while immutable admission proof evidence exists",
            migrator.GenerateScript(next, previous));
    }

    [Fact]
    public void Revoked_policy_is_a_permanent_fence_without_approval_or_backfill()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261229122000_PromotionEconomicAdmissionProofs";
        const string next = "20261229123000_PromotionEconomicPolicyRevocations";
        var up = migrator.GenerateScript(previous, next);
        Assert.Contains("CREATE TABLE promotion.campaign_economic_policy_revocations", up);
        Assert.Contains("trg_economic_revocation_fence", up);
        Assert.Contains("trg_economic_policy_revocation_close", up);
        Assert.Contains("REFERENCING NEW TABLE AS revoked_policies", up);
        Assert.Contains("ix_cpub_policy_scope", up);
        Assert.Contains("trg_economic_reject_revoked_policy", up);
        Assert.Contains("trg_economic_revocation_no_truncate", up);
        Assert.DoesNotContain("INSERT INTO promotion.campaign_economic_policy_revocations", up);
        Assert.Contains("Cannot downgrade while policy revocation evidence exists", migrator.GenerateScript(next, previous));
    }

    [Fact]
    public void Single_campaign_claim_lock_is_unique_and_does_not_delete_existing_membership()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261229123000_PromotionEconomicPolicyRevocations";
        const string next = "20261229124000_PromotionSingleCampaignClaim";
        var up = migrator.GenerateScript(previous, next);
        Assert.Contains("CREATE UNIQUE INDEX ux_pcc_single_campaign ON promotion.promotion_claim_campaigns (claim_id)", up);
        Assert.DoesNotContain("DELETE FROM promotion.promotion_claim_campaigns", up);
        Assert.Contains("Explicit owner approval required", migrator.GenerateScript(next, previous));
    }

    [Fact]
    public void Receipt_protocol_allows_single_finalization_and_forbids_committed_pending()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261229124000_PromotionSingleCampaignClaim";
        const string next = "20261229125000_PromotionAtomicReceiptFinalization";
        var up = migrator.GenerateScript(previous, next);
        Assert.Contains("ck_por_pending_shape", up);
        Assert.Contains("OLD.result_code <> 'pending' OR NEW.result_code = 'pending'", up);
        Assert.Contains("NEW.intent_hash IS DISTINCT FROM OLD.intent_hash", up);
        Assert.Contains("DEFERRABLE INITIALLY DEFERRED", up);
        Assert.Contains("Pending economic operation receipt cannot commit", up);
        Assert.Contains("Cannot downgrade receipt protocol with economic evidence", migrator.GenerateScript(next, previous));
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
