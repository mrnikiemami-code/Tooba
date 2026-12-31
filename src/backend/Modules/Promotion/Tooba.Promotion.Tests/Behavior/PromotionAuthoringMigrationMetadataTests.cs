using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

/// <summary>Offline provider metadata and migration SQL checks; never opens a database connection.</summary>
public sealed class PromotionAuthoringMigrationMetadataTests
{
    private static readonly Type[] AuthoringTypes =
        [typeof(PromotionVersion), typeof(PromotionConditionNode), typeof(PromotionConditionMember), typeof(PromotionConditionSelectionSet), typeof(PromotionSelectionEditSession), typeof(PromotionSelectionEditMember), typeof(PromotionDefinition), typeof(CommercialCampaign), typeof(CampaignCustomerSelectionSet), typeof(CampaignCustomerSelectionMember), typeof(CampaignCustomerEditSession), typeof(CampaignCustomerEditMember), typeof(CampaignCustomerMatchingOperation), typeof(CampaignCustomerTargetTree)];

    [Fact]
    public void New_authoring_tables_match_the_frozen_snapshot()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var actual = db.GetService<IDesignTimeModel>().Model;
        var snapshot = db.GetService<IModelRuntimeInitializer>().Initialize(
            db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model, designTime: true);
        foreach (var type in AuthoringTypes)
        {
            var runtime = actual.FindEntityType(type.FullName!)!;
            var frozen = snapshot.FindEntityType(type.FullName!)!;
            Assert.NotNull(runtime);
            Assert.NotNull(frozen);
            Assert.Equal(Describe(runtime), Describe(frozen));
        }
        var version = actual.FindEntityType(typeof(PromotionVersion))!;
        Assert.True(version.FindProperty(nameof(PromotionVersion.Revision))!.IsConcurrencyToken);
    }

    [Fact]
    public void Condition_adoption_identity_migration_is_additive_and_has_a_downgrade_guard()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript("20261223120000_PromotionContractProfile",
            "20261225010000_PromotionConditionSetAdoptionIdentity");
        Assert.Contains("adopted_item_scope_set_id", up);
        Assert.Contains("promotion.promotion_item_scope_selection_members", up);
        Assert.DoesNotContain("DROP TABLE", up);
        var down = migrator.GenerateScript("20261225010000_PromotionConditionSetAdoptionIdentity",
            "20261223120000_PromotionContractProfile");
        Assert.Contains("Cannot downgrade while distinct condition adoptions exist", down);
    }

    [Fact]
    public void Additive_migration_sql_is_owned_and_does_not_modify_legacy_promotions()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var migrator = db.GetService<IMigrator>();
        var script = migrator.GenerateScript(
            "20260919134400_MerchandisingCampaignFoundation",
            "20261204121000_PromotionConditionMembershipCount");
        Assert.Contains("CREATE TABLE promotion.promotion_versions", script);
        Assert.Contains("CREATE TABLE promotion.promotion_condition_nodes", script);
        Assert.Contains("CREATE TABLE promotion.promotion_condition_members", script);
        Assert.Contains("pk_promotion_condition_members", script);
        Assert.Contains("fk_promotion_condition_nodes_parent", script);
        Assert.Contains("ix_promotion_versions_single_draft", script);
        Assert.Contains("member_count", script);
        var selection = migrator.GenerateScript("20261204126000_PromotionQualifyingQuantity", "20261204127000_PromotionSelectionEditSessions");
        Assert.Contains("promotion_condition_selection_sets", selection);
        Assert.Contains("promotion_selection_edit_sessions", selection);
        Assert.Contains("promotion_selection_edit_members", selection);
        Assert.Contains("ck_promotion_condition_selection_sets_kind", selection);
        Assert.Contains("selection_set_id", selection);
        Assert.Contains("Cannot downgrade while selection edit sessions are active", migrator.GenerateScript("20261204127000_PromotionSelectionEditSessions", "20261204126000_PromotionQualifyingQuantity"));
        Assert.DoesNotContain("ALTER TABLE promotion.promotions ", script);
        Assert.DoesNotContain("UPDATE promotion.promotions ", script);
        Assert.DoesNotContain("DROP TABLE promotion.promotions", script);
    }

    [Fact]
    public void Rule_schema_migration_preserves_legacy_and_blocks_unsafe_downgrade()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript("20261204121000_PromotionConditionMembershipCount", "20261204122000_PromotionAuthoringRuleSchema");
        Assert.Contains("rule_schema_version", up);
        Assert.Contains("ck_promotions_rule_schema_version", up);
        Assert.DoesNotContain("UPDATE promotion.promotions", up);
        var down = migrator.GenerateScript("20261204122000_PromotionAuthoringRuleSchema", "20261204121000_PromotionConditionMembershipCount");
        Assert.Contains("Cannot downgrade while composable promotion drafts exist", down);
    }

    [Fact]
    public void Campaign_parent_migration_is_additive_and_preserves_standalone_rules()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript("20261204122000_PromotionAuthoringRuleSchema", "20261204123000_CommercialCampaignAuthoring");
        Assert.Contains("CREATE TABLE promotion.commercial_campaigns", up);
        Assert.Contains("fk_promotions_commercial_campaigns", up);
        Assert.Contains("ck_promotions_campaign_draft", up);
        Assert.DoesNotContain("UPDATE promotion.promotions", up);
        var down = migrator.GenerateScript("20261204123000_CommercialCampaignAuthoring", "20261204122000_PromotionAuthoringRuleSchema");
        Assert.Contains("Cannot downgrade while commercial campaign drafts exist", down);
    }

    [Fact]
    public void Scalar_migration_adds_typed_operands_without_rewriting_existing_nodes()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript("20261204123000_CommercialCampaignAuthoring", "20261204124000_PromotionScalarConditions");
        Assert.Contains("value_amount", up);
        Assert.Contains("numeric(19,4)", up);
        Assert.Contains("value_time_from", up);
        Assert.Contains("ck_promotion_condition_nodes_shape", up);
        Assert.DoesNotContain("UPDATE promotion.promotion_condition_nodes", up);
        var down = migrator.GenerateScript("20261204124000_PromotionScalarConditions", "20261204123000_CommercialCampaignAuthoring");
        Assert.Contains("Cannot downgrade while scalar promotion conditions exist", down);
    }

    [Fact]
    public void Campaign_customer_selection_schema_is_additive_and_scoped()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var actual = db.GetService<IDesignTimeModel>().Model;
        var set = actual.FindEntityType(typeof(CampaignCustomerSelectionSet))!;
        var member = actual.FindEntityType(typeof(CampaignCustomerSelectionMember))!;
        Assert.True(set.FindProperty(nameof(CampaignCustomerSelectionSet.Revision))!.IsConcurrencyToken);
        var identity = Assert.Single(set.GetIndexes().Where(x => x.IsUnique));
        Assert.Equal(new[] { "CampaignId", "Side", "CriterionId" }, identity.Properties.Select(x => x.Name).ToArray());
        Assert.Equal(new[] { "SelectionSetId", "CustomerUserId" }, member.FindPrimaryKey()!.Properties.Select(x => x.Name).ToArray());
        Assert.Equal(typeof(CommercialCampaign), Assert.Single(set.GetForeignKeys()).PrincipalEntityType.ClrType);
        Assert.Equal(typeof(CampaignCustomerSelectionSet), Assert.Single(member.GetForeignKeys()).PrincipalEntityType.ClrType);
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript("20261204127000_PromotionSelectionEditSessions", "20261205153000_CampaignCustomerSelectionFoundation");
        Assert.Contains("CREATE TABLE promotion.campaign_customer_selection_sets", up);
        Assert.Contains("CREATE TABLE promotion.campaign_customer_selection_members", up);
        Assert.Contains("ux_campaign_customer_sets_criterion", up);
        Assert.DoesNotContain("ALTER TABLE promotion.promotion_condition_", up);
        Assert.DoesNotContain("ALTER TABLE promotion.commercial_campaigns", up);
        Assert.DoesNotContain("DROP TABLE", up);
        var down = migrator.GenerateScript("20261205153000_CampaignCustomerSelectionFoundation", "20261204127000_PromotionSelectionEditSessions");
        Assert.Contains("Cannot downgrade while campaign customer selections exist", down);
    }

    [Fact]
    public void Rule_selection_set_composite_foreign_key_index_is_explicit_and_additive()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var actual = db.GetService<IDesignTimeModel>().Model;
        var entity = actual.FindEntityType(typeof(PromotionConditionSelectionSet))!;
        var index = Assert.Single(entity.GetIndexes().Where(x => x.GetDatabaseName() == "ix_promotion_condition_selection_sets_version_node"));
        Assert.False(index.IsUnique);
        Assert.Equal(new[] { "PromotionVersionId", "NodeId", "NodeDepth" }, index.Properties.Select(x => x.Name).ToArray());
        var unique = Assert.Single(entity.GetIndexes().Where(x => x.GetDatabaseName() == "ux_promotion_condition_selection_sets_node"));
        Assert.True(unique.IsUnique);
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript("20261205164000_CampaignCustomerEditSessions", "20261205195000_PromotionSelectionSetForeignKeyIndex");
        Assert.Contains("CREATE INDEX ix_promotion_condition_selection_sets_version_node ON promotion.promotion_condition_selection_sets (promotion_version_id, node_id, node_depth)", up);
        Assert.DoesNotContain("ALTER TABLE", up);
        Assert.DoesNotContain("DROP TABLE", up);
        Assert.DoesNotContain("DELETE FROM", up);
        var down = migrator.GenerateScript("20261205195000_PromotionSelectionSetForeignKeyIndex", "20261205164000_CampaignCustomerEditSessions");
        Assert.Contains("DROP INDEX promotion.ix_promotion_condition_selection_sets_version_node", down);
        Assert.DoesNotContain("DROP TABLE", down);
    }

    [Fact]
    public void Campaign_matching_receipt_migration_is_additive_and_session_owned()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var entity = db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(CampaignCustomerMatchingOperation))!;
        Assert.Equal(new[] { "SessionId", "OperationId" }, entity.FindPrimaryKey()!.Properties.Select(x => x.Name).ToArray());
        Assert.Equal(typeof(CampaignCustomerEditSession), Assert.Single(entity.GetForeignKeys()).PrincipalEntityType.ClrType);
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript("20261205195000_PromotionSelectionSetForeignKeyIndex", "20261206040000_CampaignCustomerMatchingOperations");
        Assert.Contains("CREATE TABLE promotion.campaign_customer_matching_operations", up);
        Assert.DoesNotContain("ALTER TABLE", up);
        Assert.DoesNotContain("DROP TABLE", up);
        Assert.Contains("Cannot downgrade while campaign customer matching receipts exist",
            migrator.GenerateScript("20261206040000_CampaignCustomerMatchingOperations", "20261205195000_PromotionSelectionSetForeignKeyIndex"));
    }

    [Fact]
    public void Tier_gift_supplier_migration_is_additive_and_preserves_historical_rows()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var actual = db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(CampaignBenefitTierGift))!;
        var frozen = db.GetService<IModelRuntimeInitializer>().Initialize(
            db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model, designTime: true)
            .FindEntityType(typeof(CampaignBenefitTierGift))!;
        Assert.Equal(Describe(actual), Describe(frozen));
        Assert.True(actual.FindProperty(nameof(CampaignBenefitTierGift.SupplierPartyId))!.IsNullable);
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript("20261226012000_PromotionTypedBundleScope", "20261226020000_PromotionTierGiftSupplier");
        Assert.Contains("ADD COLUMN supplier_party_id uuid NULL", up);
        Assert.Contains("ck_tier_gifts_supplier", up);
        Assert.DoesNotContain("UPDATE promotion.campaign_benefit_tier_gifts", up);
        var down = migrator.GenerateScript("20261226020000_PromotionTierGiftSupplier", "20261226012000_PromotionTypedBundleScope");
        Assert.Contains("cannot drop frozen tier gift supplier provenance", down);
    }

    [Fact]
    public void S14_economic_migration_chain_has_valid_dollar_quote_delimiters_in_both_directions()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var migrator = db.GetService<IMigrator>();
        const string before = "20261227110000_CampaignRewardSnapshots";
        const string after = "20261229132000_PromotionScopedClaimNotifications";
        foreach (var script in new[] { migrator.GenerateScript(before, after), migrator.GenerateScript(after, before) })
        {
            // This is a narrow regression for the observed single-$ typo, not a PostgreSQL parser.
            Assert.DoesNotMatch(@"\b(?:DO|AS)\s+\$(?![\w$])|\bEND\s+\$(?![\w$])", script);
            Assert.Equal(0, System.Text.RegularExpressions.Regex.Matches(script, @"(?<!\$)\$\$(?!\$)").Count % 2);
        }
        Assert.Contains("DO $$ BEGIN", migrator.GenerateScript(before, after));
        Assert.Contains("CREATE CONSTRAINT TRIGGER trg_economic_receipt_no_pending", migrator.GenerateScript(before, after));
        Assert.Contains("CREATE INDEX ix_pclaim_scope_expiry", migrator.GenerateScript(before, after));
        Assert.Contains("DROP INDEX promotion.ix_pclaim_scope_expiry", migrator.GenerateScript(after, before));
        Assert.Contains("CREATE TRIGGER trg_reconciliation_claim_admission", migrator.GenerateScript(before, after));
        Assert.Contains("Cannot downgrade active reconciliation incident latch", migrator.GenerateScript(after, before));
        Assert.Contains("CREATE UNIQUE INDEX ux_pclaim_outbox_version", migrator.GenerateScript(before, after));
        Assert.Contains("CREATE CONSTRAINT TRIGGER trg_claim_outbox_evidence", migrator.GenerateScript(before, after));
        Assert.Contains("Cannot downgrade claim notification evidence", migrator.GenerateScript(after, before));
    }

    [Fact]
    public void M2_coupon_ledger_matches_frozen_model_and_preserves_existing_schema()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var actual = db.GetService<IDesignTimeModel>().Model;
        var frozen = db.GetService<IModelRuntimeInitializer>().Initialize(
            db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model, designTime: true);
        Type[] types = [typeof(PromotionCouponRotationRow), typeof(PromotionCouponTokenRow),
            typeof(PromotionCouponLookupRow), typeof(PromotionCouponBindingRow),
            typeof(PromotionCouponRedemptionRow), typeof(PromotionCouponMovementRow)];
        foreach (var type in types)
        {
            var runtime = actual.FindEntityType(type.FullName!)!;
            var snapshot = frozen.FindEntityType(type.FullName!)!;
            Assert.NotNull(runtime);
            Assert.NotNull(snapshot);
            Assert.Equal(Describe(runtime), Describe(snapshot));
        }
        var alias = actual.FindEntityType(typeof(PromotionCouponLookupRow))!;
        Assert.Equal(new[] { "KeyVersion", "Digest" }, alias.FindPrimaryKey()!.Properties.Select(x => x.Name));
        Assert.Equal("bytea", alias.FindProperty("Digest")!.GetColumnType());
        Assert.True(alias.GetIndexes().Single(i => i.GetDatabaseName() == "ux_coupon_lookup_token_version").IsUnique);
        var token = actual.FindEntityType(typeof(PromotionCouponTokenRow))!;
        Assert.True(token.FindProperty("Version")!.IsConcurrencyToken);
        Assert.DoesNotContain(token.GetProperties(), x => x.Name.Contains("Code") || x.Name.Contains("Secret") || x.Name == "Digest");
        var redemption = actual.FindEntityType(typeof(PromotionCouponRedemptionRow))!;
        Assert.Equal("ClaimId", Assert.Single(redemption.FindPrimaryKey()!.Properties).Name);
        var migrator = db.GetService<IMigrator>();
        const string before = "20261229132000_PromotionScopedClaimNotifications";
        const string after = "20261229133000_PromotionProtectedCouponLedger";
        var up = migrator.GenerateScript(before, after);
        var down = migrator.GenerateScript(after, before);
        foreach (var type in types)
            Assert.Contains("CREATE TABLE promotion." + actual.FindEntityType(type.FullName!)!.GetTableName(), up);
        Assert.Contains("PRIMARY KEY (key_version, digest)", up);
        Assert.Contains("octet_length(digest) = 32", up);
        Assert.Contains("FOR SHARE OF r", up);
        Assert.Contains("CREATE CONSTRAINT TRIGGER trg_coupon_redemption_evidence", up);
        Assert.Contains("CREATE CONSTRAINT TRIGGER trg_coupon_counter_evidence", up);
        Assert.Contains("CREATE UNIQUE INDEX ux_coupon_movement_token_version", up);
        Assert.Contains("DEFERRABLE INITIALLY DEFERRED", up);
        Assert.DoesNotContain("coupon_code", up);
        Assert.DoesNotContain("DROP TABLE", up);
        Assert.DoesNotContain("UPDATE promotion.campaign_limits", up);
        Assert.Contains("Cannot downgrade while coupon evidence exists", down);
        Assert.Contains("DROP TRIGGER trg_coupon_claim_evidence ON promotion.promotion_claims", down);
        foreach (var script in new[] { up, down })
        {
            Assert.DoesNotMatch(@"\b(?:DO|AS)\s+\$(?![\w$])|\bEND\s+\$(?![\w$])", script);
            Assert.Equal(0, System.Text.RegularExpressions.Regex.Matches(script, @"(?<!\$)\$\$(?!\$)").Count % 2);
        }
    }

    [Fact]
    public void Coupon_shared_rate_schema_matches_snapshot_and_preserves_counter_state()
    {
        using var db = new PromotionDbContextFactory().CreateDbContext([]);
        var actual = db.GetService<IDesignTimeModel>().Model;
        var frozen = db.GetService<IModelRuntimeInitializer>().Initialize(
            db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model, designTime: true);
        foreach (var type in new[] { typeof(PromotionCouponRateScopeRow), typeof(PromotionCouponRatePartitionRow) })
        {
            var runtime = actual.FindEntityType(type.FullName!)!;
            var snapshot = frozen.FindEntityType(type.FullName!)!;
            Assert.NotNull(runtime);
            Assert.NotNull(snapshot);
            Assert.Equal(Describe(runtime), Describe(snapshot));
            Assert.DoesNotContain(runtime.GetProperties(), p => p.Name.Contains("Code") || p.Name.Contains("Secret") || p.Name.Contains("UserId"));
        }
        var up = db.GetService<IMigrator>().GenerateScript("20261229134000_PromotionCouponReconciliationIndex",
            "20261230100000_PromotionCouponSharedRateBoundary");
        Assert.Contains("CREATE FUNCTION promotion.record_coupon_attempt", up);
        Assert.Contains("FOR UPDATE", up);
        Assert.Contains("p_version < v_state.policy_version", up);
        Assert.Contains("clock_timestamp()", up);
        Assert.DoesNotContain("DROP TABLE", up);

        var migrator = db.GetService<IMigrator>();
        const string beforeNetwork = "20261230100000_PromotionCouponSharedRateBoundary";
        const string afterNetwork = "20261230210000_PromotionCouponNetworkKeyContinuity";
        var network = migrator.GenerateScript(beforeNetwork, afterNetwork);
        Assert.Contains("ADD COLUMN network_key_fingerprint", network);
        Assert.Contains("AS $old_rate$ SELECT false $old_rate$", network);
        Assert.Contains("v_start <= v_state.window_start_seconds OR p_version <= v_state.policy_version", network);
        Assert.DoesNotContain("DROP TABLE", network);
        Assert.Throws<NotSupportedException>(() => migrator.GenerateScript(afterNetwork, beforeNetwork));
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
