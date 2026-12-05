using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>تعداد پایدار عضویت برای جلوگیری از شمارش کامل مجموعه در هر ویرایش.</summary>
    public partial class PromotionConditionMembershipCount : Migration
    {
/// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>("member_count", "promotion_condition_nodes", schema: "promotion",
                type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.Sql("""
                UPDATE promotion.promotion_condition_nodes n
                SET member_count = m.count
                FROM (SELECT node_id, count(*)::integer AS count
                      FROM promotion.promotion_condition_members GROUP BY node_id) m
                WHERE n.node_id = m.node_id
                """);
            migrationBuilder.AddCheckConstraint("ck_promotion_condition_nodes_member_count",
                "promotion_condition_nodes", "member_count >= 0 AND (node_kind <> 'group' OR member_count = 0) AND (comparison_operator IS NULL OR comparison_operator NOT IN ('eq','neq') OR member_count <= 1)", schema: "promotion");
        }

/// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint("ck_promotion_condition_nodes_member_count", "promotion_condition_nodes", schema: "promotion");
            migrationBuilder.DropColumn("member_count", "promotion_condition_nodes", schema: "promotion");
        }
    }
}
