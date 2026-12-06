using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Adds durable session-local all-matching receipts without rewriting existing membership.</summary>
public partial class CampaignCustomerMatchingOperations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "campaign_customer_matching_operations", schema: "promotion",
            columns: table => new
            {
                session_id = table.Column<Guid>(type: "uuid", nullable: false),
                operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                input_revision = table.Column<long>(type: "bigint", nullable: false),
                result_revision = table.Column<long>(type: "bigint", nullable: false),
                matching_count = table.Column<int>(type: "integer", nullable: false),
                added_count = table.Column<int>(type: "integer", nullable: false),
                member_count = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_campaign_customer_matching_operations", x => new { x.session_id, x.operation_id });
                table.CheckConstraint("ck_campaign_customer_matching_identity", "operation_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.CheckConstraint("ck_campaign_customer_matching_counts", "input_revision >= 1 AND input_revision < 9223372036854775807 AND result_revision = input_revision + 1 AND matching_count BETWEEN 0 AND 500000 AND added_count BETWEEN 0 AND matching_count AND member_count BETWEEN added_count AND 500000");
                table.CheckConstraint("ck_campaign_customer_matching_fingerprint", "fingerprint ~ '^[0-9A-F]{64}$'");
                table.ForeignKey("fk_campaign_customer_matching_session", x => x.session_id,
                    principalSchema: "promotion", principalTable: "campaign_customer_edit_sessions",
                    principalColumn: "session_id", onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            LOCK TABLE promotion.campaign_customer_matching_operations IN ACCESS EXCLUSIVE MODE;
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM promotion.campaign_customer_matching_operations) THEN
                    RAISE EXCEPTION 'Cannot downgrade while campaign customer matching receipts exist';
                END IF;
            END $$;
            """);
        migrationBuilder.DropTable(name: "campaign_customer_matching_operations", schema: "promotion");
    }
}
