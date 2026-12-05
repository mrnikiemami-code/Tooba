using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>Additive campaign customer selection storage.</summary>
    public partial class CampaignCustomerSelectionFoundation : Migration
    {
/// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "campaign_customer_selection_sets", schema: "promotion",
                columns: table => new
                {
                    selection_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    campaign_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criterion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    side = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    member_count = table.Column<int>(type: "integer", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_customer_selection_sets", x => x.selection_set_id);
                    table.CheckConstraint("ck_campaign_customer_sets_identity", "selection_set_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND criterion_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_campaign_customer_sets_side", "side IN ('include','exclude')");
                    table.CheckConstraint("ck_campaign_customer_sets_counts", "member_count BETWEEN 0 AND 500000 AND revision >= 1");
                    table.ForeignKey("fk_campaign_customer_sets_campaign", x => x.campaign_id,
                        principalSchema: "promotion", principalTable: "commercial_campaigns",
                        principalColumn: "campaign_id", onDelete: ReferentialAction.Restrict);
                });
            migrationBuilder.CreateIndex(
                name: "ux_campaign_customer_sets_criterion", schema: "promotion", table: "campaign_customer_selection_sets",
                columns: new[] { "campaign_id", "side", "criterion_id" }, unique: true);

            migrationBuilder.CreateTable(
                name: "campaign_customer_selection_members", schema: "promotion",
                columns: table => new
                {
                    selection_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_customer_selection_members", x => new { x.selection_set_id, x.customer_user_id });
                    table.CheckConstraint("ck_campaign_customer_members_user", "customer_user_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey("fk_campaign_customer_members_set", x => x.selection_set_id,
                        principalSchema: "promotion", principalTable: "campaign_customer_selection_sets",
                        principalColumn: "selection_set_id", onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.CreateIndex(
                name: "ix_campaign_customer_members_user", schema: "promotion", table: "campaign_customer_selection_members", column: "customer_user_id");
        }

/// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                LOCK TABLE promotion.campaign_customer_selection_sets, promotion.campaign_customer_selection_members IN ACCESS EXCLUSIVE MODE;
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM promotion.campaign_customer_selection_sets)
                       OR EXISTS (SELECT 1 FROM promotion.campaign_customer_selection_members) THEN
                        RAISE EXCEPTION 'Cannot downgrade while campaign customer selections exist';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(name: "campaign_customer_selection_members", schema: "promotion");
            migrationBuilder.DropTable(name: "campaign_customer_selection_sets", schema: "promotion");
        }
    }
}
