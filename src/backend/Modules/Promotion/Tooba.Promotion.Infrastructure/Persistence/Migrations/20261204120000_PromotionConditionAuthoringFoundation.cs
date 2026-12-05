using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>افزودن زیرساخت تألیف نسخه‌دار بدون تغییر پروموشن‌های موجود.</summary>
    public partial class PromotionConditionAuthoringFoundation : Migration
    {
/// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "promotion_versions", schema: "promotion",
                columns: table => new
                {
                    promotion_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    promotion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_number = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promotion_versions", x => x.promotion_version_id);
                    table.ForeignKey("fk_promotion_versions_promotions", x => x.promotion_id, principalSchema: "promotion", principalTable: "promotions", principalColumn: "promotion_id", onDelete: ReferentialAction.Restrict);
                    table.CheckConstraint("ck_promotion_versions_number", "version_number >= 1");
                    table.CheckConstraint("ck_promotion_versions_revision", "revision >= 1");
                    table.CheckConstraint("ck_promotion_versions_draft_state", "state IN ('draft','abandoned')");
                });
            migrationBuilder.CreateTable(
                name: "promotion_condition_nodes", schema: "promotion",
                columns: table => new
                {
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    promotion_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_node_id = table.Column<Guid>(type: "uuid", nullable: true),
                    parent_depth = table.Column<short>(type: "smallint", nullable: true),
                    depth = table.Column<short>(type: "smallint", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    node_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    group_operator = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    predicate_family = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    predicate_fact = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    comparison_operator = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    include_descendants = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promotion_condition_nodes", x => x.node_id);
                    table.UniqueConstraint("ak_promotion_condition_nodes_version_node_depth", x => new { x.promotion_version_id, x.node_id, x.depth });
                    table.ForeignKey("fk_promotion_condition_nodes_versions", x => x.promotion_version_id, principalSchema: "promotion", principalTable: "promotion_versions", principalColumn: "promotion_version_id", onDelete: ReferentialAction.Restrict);
                    table.ForeignKey("fk_promotion_condition_nodes_parent", x => new { x.promotion_version_id, x.parent_node_id, x.parent_depth },
                        principalSchema: "promotion", principalTable: "promotion_condition_nodes", principalColumns: new[] { "promotion_version_id", "node_id", "depth" }, onDelete: ReferentialAction.Restrict);
                    table.CheckConstraint("ck_promotion_condition_nodes_depth", "depth BETWEEN 1 AND 8");
                    table.CheckConstraint("ck_promotion_condition_nodes_parent", "(parent_node_id IS NULL AND parent_depth IS NULL AND depth = 1 AND sort_order = 0) OR (parent_node_id IS NOT NULL AND parent_depth IS NOT NULL AND parent_depth = depth - 1 AND depth > 1)");
                    table.CheckConstraint("ck_promotion_condition_nodes_sort", "sort_order >= 0");
                    table.CheckConstraint("ck_promotion_condition_nodes_shape", "(node_kind = 'group' AND group_operator IS NOT NULL AND group_operator IN ('all','any','not') AND predicate_family IS NULL AND predicate_fact IS NULL AND comparison_operator IS NULL AND NOT include_descendants) OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND predicate_family IS NOT NULL AND predicate_family = 'target' AND predicate_fact IS NOT NULL AND predicate_fact IN ('offer_id','product_id','variant_id','brand_id','category_id','seller_party_id') AND comparison_operator IS NOT NULL AND ((predicate_fact = 'offer_id' AND comparison_operator IN ('in','not_in','all_of')) OR (predicate_fact <> 'offer_id' AND comparison_operator IN ('eq','neq','in','not_in'))) AND (NOT include_descendants OR predicate_fact = 'category_id'))");
                });
            migrationBuilder.CreateTable(
                name: "promotion_condition_members", schema: "promotion",
                columns: table => new
                {
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promotion_condition_members", x => new { x.node_id, x.reference_id });
                    table.ForeignKey("fk_promotion_condition_members_nodes", x => x.node_id, principalSchema: "promotion", principalTable: "promotion_condition_nodes", principalColumn: "node_id", onDelete: ReferentialAction.Cascade);
                    table.CheckConstraint("ck_promotion_condition_members_reference", "reference_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                });
            migrationBuilder.CreateIndex("ix_promotion_versions_number", "promotion_versions", new[] { "promotion_id", "version_number" }, schema: "promotion", unique: true);
            migrationBuilder.CreateIndex("ix_promotion_versions_single_draft", "promotion_versions", "promotion_id", schema: "promotion", unique: true, filter: "state = 'draft'");
            migrationBuilder.CreateIndex("ix_promotion_condition_nodes_root", "promotion_condition_nodes", "promotion_version_id", schema: "promotion", unique: true, filter: "parent_node_id IS NULL");
            migrationBuilder.CreateIndex("ix_promotion_condition_nodes_tree", "promotion_condition_nodes", new[] { "promotion_version_id", "parent_node_id", "sort_order" }, schema: "promotion", unique: true);
            migrationBuilder.CreateIndex("ix_promotion_condition_nodes_parent", "promotion_condition_nodes", new[] { "promotion_version_id", "parent_node_id", "parent_depth" }, schema: "promotion");
            migrationBuilder.CreateIndex("ix_promotion_condition_members_reference", "promotion_condition_members", "reference_id", schema: "promotion");
        }

/// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable("promotion_condition_members", schema: "promotion");
            migrationBuilder.DropTable("promotion_condition_nodes", schema: "promotion");
            migrationBuilder.DropTable("promotion_versions", schema: "promotion");
        }
    }
}
