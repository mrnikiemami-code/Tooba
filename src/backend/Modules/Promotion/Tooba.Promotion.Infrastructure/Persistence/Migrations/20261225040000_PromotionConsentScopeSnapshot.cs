using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Freezes authored participation scope independent of mutable draft conditions.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261225040000_PromotionConsentScopeSnapshot")]
public sealed class PromotionConsentScopeSnapshot : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "campaign_consent_scope_snapshots", schema: "promotion",
            columns: table => new
            {
                revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                terms_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                scope_material = table.Column<string>(type: "text", nullable: false),
                metadata_json = table.Column<string>(type: "text", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_campaign_consent_scope_snapshots", x => x.revision_id);
                table.ForeignKey("fk_consent_scope_revision", x => x.revision_id,
                    principalSchema: "promotion", principalTable: "campaign_contract_revisions",
                    principalColumn: "revision_id", onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateTable(
            name: "campaign_consent_scope_members", schema: "promotion",
            columns: table => new
            {
                revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                selection_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                reference_id = table.Column<Guid>(type: "uuid", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_campaign_consent_scope_members", x => new { x.revision_id, x.selection_set_id, x.reference_id });
                table.ForeignKey("fk_consent_members_snapshot", x => x.revision_id,
                    principalSchema: "promotion", principalTable: "campaign_consent_scope_snapshots",
                    principalColumn: "revision_id", onDelete: ReferentialAction.Restrict);
            });
        // Reuse the S11 contract-child guard: inserts are allowed only while the revision is draft,
        // so frozen history is write-once once confirmation commits.
        migrationBuilder.Sql("""
            CREATE TRIGGER trg_contract_guard_campaign_consent_scope_snapshots
                BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_consent_scope_snapshots
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
            CREATE TRIGGER trg_contract_guard_campaign_consent_scope_members
                BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_consent_scope_members
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // A downgrade must not silently erase confirmed consent history.
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM promotion.campaign_consent_scope_snapshots) THEN
                    RAISE EXCEPTION 'Cannot downgrade while frozen consent history exists';
                END IF;
            END $$;
            """);
        migrationBuilder.DropTable("campaign_consent_scope_members", "promotion");
        migrationBuilder.DropTable("campaign_consent_scope_snapshots", "promotion");
    }
}
