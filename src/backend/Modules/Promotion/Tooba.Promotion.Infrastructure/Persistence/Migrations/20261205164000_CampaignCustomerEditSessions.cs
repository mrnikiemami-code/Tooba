using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
/// <summary>Promotion infrastructure public member.</summary>
    public partial class CampaignCustomerEditSessions : Migration
    {
/// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "campaign_customer_edit_sessions", schema: "promotion",
                columns: table => new
                {
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    campaign_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criterion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    side = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    selection_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    base_campaign_revision = table.Column<long>(type: "bigint", nullable: false),
                    base_set_revision = table.Column<long>(type: "bigint", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    member_count = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_customer_edit_sessions", x => x.session_id);
                    table.CheckConstraint("ck_campaign_customer_edit_identity", "session_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND actor_user_id <> '00000000-0000-0000-0000-000000000000'::uuid AND criterion_id <> '00000000-0000-0000-0000-000000000000'::uuid AND selection_set_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_campaign_customer_edit_side", "side IN ('include','exclude')");
                    table.CheckConstraint("ck_campaign_customer_edit_revision", "base_campaign_revision >= 1 AND base_set_revision >= 0 AND revision >= 1 AND member_count BETWEEN 0 AND 500000");
                    table.CheckConstraint("ck_campaign_customer_edit_state", "(state = 'editing' AND closed_at IS NULL) OR (state IN ('confirmed','cancelled','expired') AND closed_at IS NOT NULL)");
                    table.CheckConstraint("ck_campaign_customer_edit_window", "expires_at > created_at AND (closed_at IS NULL OR closed_at >= created_at)");
                    table.CheckConstraint("ck_campaign_customer_edit_new", "base_set_revision > 0 OR selection_set_id = session_id");
                    table.ForeignKey("fk_campaign_customer_edit_campaign", x => x.campaign_id,
                        principalSchema: "promotion", principalTable: "commercial_campaigns",
                        principalColumn: "campaign_id", onDelete: ReferentialAction.Restrict);
                });
            migrationBuilder.CreateIndex(name: "ix_campaign_customer_edit_scope", schema: "promotion", table: "campaign_customer_edit_sessions", columns: new[] { "campaign_id", "actor_user_id", "criterion_id", "side" });
            migrationBuilder.CreateIndex(name: "ix_campaign_customer_edit_expiry", schema: "promotion", table: "campaign_customer_edit_sessions", columns: new[] { "state", "expires_at" });

            migrationBuilder.CreateTable(
                name: "campaign_customer_edit_members", schema: "promotion",
                columns: table => new
                {
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_selected = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_customer_edit_members", x => new { x.session_id, x.customer_user_id });
                    table.CheckConstraint("ck_campaign_customer_edit_member_user", "customer_user_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey("fk_campaign_customer_edit_members_session", x => x.session_id,
                        principalSchema: "promotion", principalTable: "campaign_customer_edit_sessions",
                        principalColumn: "session_id", onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.CreateIndex(name: "ix_campaign_customer_edit_member_effective", schema: "promotion", table: "campaign_customer_edit_members",
                columns: new[] { "session_id", "is_selected", "customer_user_id" });
        }

/// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                LOCK TABLE promotion.campaign_customer_edit_sessions, promotion.campaign_customer_edit_members IN ACCESS EXCLUSIVE MODE;
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM promotion.campaign_customer_edit_sessions) OR EXISTS (SELECT 1 FROM promotion.campaign_customer_edit_members) THEN
                        RAISE EXCEPTION 'Cannot downgrade while campaign customer edit receipts exist';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(name: "campaign_customer_edit_members", schema: "promotion");
            migrationBuilder.DropTable(name: "campaign_customer_edit_sessions", schema: "promotion");
        }
    }
}
