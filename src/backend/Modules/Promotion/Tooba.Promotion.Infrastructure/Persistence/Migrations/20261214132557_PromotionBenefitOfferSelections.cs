using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PromotionBenefitOfferSelections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "promotion_benefit_offer_selection_operations",
                schema: "promotion",
                columns: table => new
                {
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    result_revision = table.Column<long>(type: "bigint", nullable: false),
                    result_member_count = table.Column<int>(type: "integer", nullable: false),
                    added = table.Column<int>(type: "integer", nullable: false),
                    removed = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promotion_benefit_offer_selection_operations", x => x.operation_id);
                    table.CheckConstraint("ck_benefit_offer_selection_operations_counts", "result_revision >= 1 AND result_member_count >= 0 AND added >= 0 AND removed >= 0");
                });

            migrationBuilder.CreateTable(
                name: "promotion_benefit_offer_selection_sets",
                schema: "promotion",
                columns: table => new
                {
                    selection_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_seller_id = table.Column<Guid>(type: "uuid", nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    special_price_minor = table.Column<long>(type: "bigint", nullable: false),
                    market = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    member_count = table.Column<int>(type: "integer", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promotion_benefit_offer_selection_sets", x => x.selection_set_id);
                    table.CheckConstraint("ck_benefit_offer_selection_sets_counts", "member_count >= 0 AND member_count <= 500000 AND revision >= 1 AND special_price_minor > 0");
                    table.CheckConstraint("ck_benefit_offer_selection_sets_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_benefit_offer_selection_sets_market", "char_length(market) BETWEEN 1 AND 16");
                });

            migrationBuilder.CreateTable(
                name: "promotion_benefit_offer_selection_members",
                schema: "promotion",
                columns: table => new
                {
                    selection_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promotion_benefit_offer_selection_members", x => new { x.selection_set_id, x.offer_id });
                    table.CheckConstraint("ck_benefit_offer_selection_members_offer", "offer_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "fk_benefit_offer_selection_members_sets",
                        column: x => x.selection_set_id,
                        principalSchema: "promotion",
                        principalTable: "promotion_benefit_offer_selection_sets",
                        principalColumn: "selection_set_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "promotion_benefit_offer_selection_sessions",
                schema: "promotion",
                columns: table => new
                {
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    selection_set_id = table.Column<Guid>(type: "uuid", nullable: true),
                    owner_seller_id = table.Column<Guid>(type: "uuid", nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    special_price_minor = table.Column<long>(type: "bigint", nullable: false),
                    market = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    base_set_revision = table.Column<long>(type: "bigint", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    member_count = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    cleared_base = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    committed_set_revision = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promotion_benefit_offer_selection_sessions", x => x.session_id);
                    table.CheckConstraint("ck_benefit_offer_selection_sessions_counts", "member_count >= 0 AND member_count <= 500000 AND revision >= 1 AND base_set_revision >= 0 AND special_price_minor > 0");
                    table.CheckConstraint("ck_benefit_offer_selection_sessions_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_benefit_offer_selection_sessions_market", "char_length(market) BETWEEN 1 AND 16");
                    table.CheckConstraint("ck_benefit_offer_selection_sessions_state", "state IN ('editing','confirmed','cancelled','expired')");
                    table.CheckConstraint("ck_benefit_offer_selection_sessions_window", "expires_at > created_at AND (closed_at IS NULL OR closed_at >= created_at)");
                    table.ForeignKey(
                        name: "fk_benefit_offer_selection_sessions_sets",
                        column: x => x.selection_set_id,
                        principalSchema: "promotion",
                        principalTable: "promotion_benefit_offer_selection_sets",
                        principalColumn: "selection_set_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "promotion_benefit_offer_selection_session_members",
                schema: "promotion",
                columns: table => new
                {
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_selected = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promotion_benefit_offer_selection_session_members", x => new { x.session_id, x.offer_id });
                    table.CheckConstraint("ck_benefit_offer_selection_session_members_offer", "offer_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "fk_benefit_offer_selection_session_members_sessions",
                        column: x => x.session_id,
                        principalSchema: "promotion",
                        principalTable: "promotion_benefit_offer_selection_sessions",
                        principalColumn: "session_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_benefit_offer_selection_members_offer",
                schema: "promotion",
                table: "promotion_benefit_offer_selection_members",
                column: "offer_id");

            migrationBuilder.CreateIndex(
                name: "ix_benefit_offer_selection_session_members_effective",
                schema: "promotion",
                table: "promotion_benefit_offer_selection_session_members",
                columns: new[] { "session_id", "is_selected", "offer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_benefit_offer_selection_sessions_expiry",
                schema: "promotion",
                table: "promotion_benefit_offer_selection_sessions",
                columns: new[] { "state", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_promotion_benefit_offer_selection_sessions_selection_set_id",
                schema: "promotion",
                table: "promotion_benefit_offer_selection_sessions",
                column: "selection_set_id");

            migrationBuilder.CreateIndex(
                name: "ux_benefit_offer_selection_sessions_request",
                schema: "promotion",
                table: "promotion_benefit_offer_selection_sessions",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_benefit_offer_selection_sets_owner",
                schema: "promotion",
                table: "promotion_benefit_offer_selection_sets",
                columns: new[] { "owner_seller_id", "selection_set_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "promotion_benefit_offer_selection_members",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "promotion_benefit_offer_selection_operations",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "promotion_benefit_offer_selection_session_members",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "promotion_benefit_offer_selection_sessions",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "promotion_benefit_offer_selection_sets",
                schema: "promotion");
        }
    }
}
