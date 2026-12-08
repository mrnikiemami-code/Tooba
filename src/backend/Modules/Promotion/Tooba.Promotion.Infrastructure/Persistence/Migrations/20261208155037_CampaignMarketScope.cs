using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CampaignMarketScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "market",
                schema: "promotion",
                table: "commercial_campaigns",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_commercial_campaigns_market",
                schema: "promotion",
                table: "commercial_campaigns",
                sql: "market IS NULL OR (char_length(market) BETWEEN 1 AND 16 AND market = btrim(market))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_commercial_campaigns_market",
                schema: "promotion",
                table: "commercial_campaigns");

            migrationBuilder.DropColumn(
                name: "market",
                schema: "promotion",
                table: "commercial_campaigns");
        }
    }
}
