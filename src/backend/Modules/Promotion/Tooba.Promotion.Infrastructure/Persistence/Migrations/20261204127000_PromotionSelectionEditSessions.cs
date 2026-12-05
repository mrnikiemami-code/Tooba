using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>Version-owned normalized selection sets and durable, cancellable edit overlays.</summary>
    public partial class PromotionSelectionEditSessions : Migration
    {
/// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "promotion_condition_selection_sets",
                schema: "promotion",
                columns: table => new
                {
                    selection_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    promotion_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_depth = table.Column<short>(type: "smallint", nullable: false),
                    reference_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    member_count = table.Column<int>(type: "integer", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    maximum_members = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promotion_condition_selection_sets", x => x.selection_set_id);
                    table.CheckConstraint("ck_promotion_condition_selection_sets_counts",
                        "member_count >= 0 AND maximum_members BETWEEN 1 AND 500000 AND member_count <= maximum_members AND revision >= 1");
                    table.CheckConstraint("ck_promotion_condition_selection_sets_kind",
                        "reference_kind IN ('offer_id','product_id','variant_id','brand_id','category_id','seller_party_id')");
                    table.ForeignKey("fk_promotion_condition_selection_sets_nodes",
                        x => new { x.promotion_version_id, x.node_id, x.node_depth },
                        principalSchema: "promotion", principalTable: "promotion_condition_nodes",
                        principalColumns: new[] { "promotion_version_id", "node_id", "depth" }, onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                INSERT INTO promotion.promotion_condition_selection_sets
                    (selection_set_id, promotion_version_id, node_id, node_depth, reference_kind,
                     member_count, revision, maximum_members, created_at)
                SELECT gen_random_uuid(), n.promotion_version_id, n.node_id, n.depth,
                       COALESCE(n.reference_kind, n.predicate_fact), n.member_count, 1,
                       CASE WHEN n.predicate_family = 'target' AND n.comparison_operator IN ('eq','neq')
                            THEN 1 ELSE 500000 END,
                       n.created_at
                FROM promotion.promotion_condition_nodes n
                WHERE n.predicate_family IN ('target','qualifying_quantity')
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "selection_set_id",
                schema: "promotion",
                table: "promotion_condition_members",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_promotion_condition_selection_sets_node",
                schema: "promotion", table: "promotion_condition_selection_sets", column: "node_id", unique: true);

            migrationBuilder.Sql("""
                UPDATE promotion.promotion_condition_members m
                SET selection_set_id = s.selection_set_id
                FROM promotion.promotion_condition_selection_sets s
                WHERE s.node_id = m.node_id
                """);

            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM promotion.promotion_condition_members WHERE selection_set_id IS NULL) THEN
                        RAISE EXCEPTION 'Cannot migrate membership rows without an owning selection set';
                    END IF;
                END $$;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "selection_set_id",
                schema: "promotion",
                table: "promotion_condition_members",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.DropForeignKey(
                name: "fk_promotion_condition_members_nodes",
                schema: "promotion",
                table: "promotion_condition_members");
            migrationBuilder.DropPrimaryKey(
                name: "pk_promotion_condition_members",
                schema: "promotion",
                table: "promotion_condition_members");
            migrationBuilder.DropIndex(
                name: "ix_promotion_condition_members_reference",
                schema: "promotion",
                table: "promotion_condition_members");
            migrationBuilder.DropColumn(
                name: "node_id",
                schema: "promotion",
                table: "promotion_condition_members");

            migrationBuilder.AddPrimaryKey(
                name: "pk_promotion_condition_members",
                schema: "promotion",
                table: "promotion_condition_members",
                columns: new[] { "selection_set_id", "reference_id" });
            migrationBuilder.AddForeignKey(
                name: "fk_promotion_condition_members_selection_sets",
                schema: "promotion",
                table: "promotion_condition_members",
                column: "selection_set_id",
                principalSchema: "promotion",
                principalTable: "promotion_condition_selection_sets",
                principalColumn: "selection_set_id",
                onDelete: ReferentialAction.Cascade);
            migrationBuilder.CreateIndex(
                name: "ix_promotion_condition_members_reference",
                schema: "promotion",
                table: "promotion_condition_members",
                column: "reference_id");

            migrationBuilder.CreateTable(
                name: "promotion_selection_edit_sessions",
                schema: "promotion",
                columns: table => new
                {
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    selection_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    base_version_revision = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("pk_promotion_selection_edit_sessions", x => x.session_id);
                    table.CheckConstraint("ck_promotion_selection_edit_sessions_revision",
                        "base_version_revision >= 1 AND base_set_revision >= 1 AND revision >= 1 AND member_count >= 0");
                    table.CheckConstraint("ck_promotion_selection_edit_sessions_state",
                        "state IN ('editing','confirmed','cancelled','expired')");
                    table.CheckConstraint("ck_promotion_selection_edit_sessions_window",
                        "expires_at > created_at AND (closed_at IS NULL OR closed_at >= created_at)");
                    table.ForeignKey("fk_promotion_selection_edit_sessions_sets", x => x.selection_set_id,
                        principalSchema: "promotion", principalTable: "promotion_condition_selection_sets",
                        principalColumn: "selection_set_id", onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_promotion_selection_edit_sessions_expiry",
                schema: "promotion",
                table: "promotion_selection_edit_sessions",
                column: "expires_at",
                filter: "state = 'editing'");
            migrationBuilder.CreateIndex(
                name: "ix_promotion_selection_edit_sessions_set_state",
                schema: "promotion",
                table: "promotion_selection_edit_sessions",
                columns: new[] { "selection_set_id", "state", "expires_at" });

            migrationBuilder.CreateTable(
                name: "promotion_selection_edit_members",
                schema: "promotion",
                columns: table => new
                {
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_selected = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promotion_selection_edit_members", x => new { x.session_id, x.reference_id });
                    table.CheckConstraint("ck_promotion_selection_edit_members_reference",
                        "reference_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey("fk_promotion_selection_edit_members_sessions", x => x.session_id,
                        principalSchema: "promotion", principalTable: "promotion_selection_edit_sessions",
                        principalColumn: "session_id", onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.CreateIndex(
                name: "ix_promotion_selection_edit_members_effective",
                schema: "promotion",
                table: "promotion_selection_edit_members",
                columns: new[] { "session_id", "is_selected", "reference_id" });
        }

/// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM promotion.promotion_selection_edit_sessions
                        WHERE state = 'editing'
                    ) THEN
                        RAISE EXCEPTION 'Cannot downgrade while selection edit sessions are active';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(name: "promotion_selection_edit_members", schema: "promotion");
            migrationBuilder.DropTable(name: "promotion_selection_edit_sessions", schema: "promotion");

            migrationBuilder.AddColumn<Guid>(
                name: "node_id",
                schema: "promotion",
                table: "promotion_condition_members",
                type: "uuid",
                nullable: true);
            migrationBuilder.Sql("""
                UPDATE promotion.promotion_condition_members m
                SET node_id = s.node_id
                FROM promotion.promotion_condition_selection_sets s
                WHERE s.selection_set_id = m.selection_set_id
                """);
            migrationBuilder.AlterColumn<Guid>(
                name: "node_id",
                schema: "promotion",
                table: "promotion_condition_members",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.DropForeignKey(
                name: "fk_promotion_condition_members_selection_sets",
                schema: "promotion",
                table: "promotion_condition_members");
            migrationBuilder.DropPrimaryKey(
                name: "pk_promotion_condition_members",
                schema: "promotion",
                table: "promotion_condition_members");
            migrationBuilder.DropIndex(
                name: "ix_promotion_condition_members_reference",
                schema: "promotion",
                table: "promotion_condition_members");
            migrationBuilder.DropColumn(
                name: "selection_set_id",
                schema: "promotion",
                table: "promotion_condition_members");

            migrationBuilder.AddPrimaryKey(
                name: "pk_promotion_condition_members",
                schema: "promotion",
                table: "promotion_condition_members",
                columns: new[] { "node_id", "reference_id" });
            migrationBuilder.AddForeignKey(
                name: "fk_promotion_condition_members_nodes",
                schema: "promotion",
                table: "promotion_condition_members",
                column: "node_id",
                principalSchema: "promotion",
                principalTable: "promotion_condition_nodes",
                principalColumn: "node_id",
                onDelete: ReferentialAction.Cascade);
            migrationBuilder.CreateIndex(
                name: "ix_promotion_condition_members_reference",
                schema: "promotion",
                table: "promotion_condition_members",
                column: "reference_id");

            migrationBuilder.DropTable(name: "promotion_condition_selection_sets", schema: "promotion");
        }
    }
}
