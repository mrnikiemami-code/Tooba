using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PromotionGiftCommitmentIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_campaign_gift_commitments_benefit_id",
                schema: "promotion",
                table: "campaign_gift_commitments",
                column: "benefit_id");

            migrationBuilder.CreateIndex(
                name: "ix_campaign_gift_commitment_shares_allocation_id",
                schema: "promotion",
                table: "campaign_gift_commitment_shares",
                column: "allocation_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_campaign_gift_commitment_shares_allocation_id",
                schema: "promotion",
                table: "campaign_gift_commitment_shares");

            migrationBuilder.DropIndex(
                name: "ix_campaign_gift_commitments_benefit_id",
                schema: "promotion",
                table: "campaign_gift_commitments");
        }
    }
}
