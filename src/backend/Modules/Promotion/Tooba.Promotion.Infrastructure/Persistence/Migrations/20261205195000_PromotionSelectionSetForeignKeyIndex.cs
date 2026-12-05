using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>Materializes the rule selection set composite foreign-key index explicitly.</summary>
    public partial class PromotionSelectionSetForeignKeyIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_promotion_condition_selection_sets_version_node",
                schema: "promotion",
                table: "promotion_condition_selection_sets",
                columns: new[] { "promotion_version_id", "node_id", "node_depth" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_promotion_condition_selection_sets_version_node",
                schema: "promotion",
                table: "promotion_condition_selection_sets");
        }
    }
}
