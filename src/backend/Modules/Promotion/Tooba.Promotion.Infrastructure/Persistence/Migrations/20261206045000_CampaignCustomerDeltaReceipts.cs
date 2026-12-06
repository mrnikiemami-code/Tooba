using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Extends the existing durable operation ledger to explicit delta and clear receipts.</summary>
public partial class CampaignCustomerDeltaReceipts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("operation_kind", "campaign_customer_matching_operations",
            type: "character varying(8)", maxLength: 8, nullable: false, defaultValue: "matching", schema: "promotion");
        migrationBuilder.AddColumn<int>("removed_count", "campaign_customer_matching_operations",
            type: "integer", nullable: false, defaultValue: 0, schema: "promotion");
        migrationBuilder.AddCheckConstraint("ck_campaign_customer_matching_kind", "campaign_customer_matching_operations",
            "operation_kind IN ('matching','delta','clear') AND removed_count BETWEEN 0 AND 500000 AND (operation_kind <> 'matching' OR removed_count = 0) AND (operation_kind <> 'clear' OR (matching_count = 0 AND added_count = 0 AND member_count = 0))", schema: "promotion");
        // Defaults backfill the prior receipts only; new records must explicitly specify their operation.
        migrationBuilder.Sql("ALTER TABLE promotion.campaign_customer_matching_operations ALTER COLUMN operation_kind DROP DEFAULT, ALTER COLUMN removed_count DROP DEFAULT");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            LOCK TABLE promotion.campaign_customer_matching_operations IN ACCESS EXCLUSIVE MODE;
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM promotion.campaign_customer_matching_operations WHERE operation_kind <> 'matching') THEN
                    RAISE EXCEPTION 'Cannot downgrade while delta or clear receipts exist';
                END IF;
            END $$;
            """);
        migrationBuilder.DropCheckConstraint("ck_campaign_customer_matching_kind", "campaign_customer_matching_operations", schema: "promotion");
        migrationBuilder.DropColumn("removed_count", "campaign_customer_matching_operations", schema: "promotion");
        migrationBuilder.DropColumn("operation_kind", "campaign_customer_matching_operations", schema: "promotion");
    }
}
