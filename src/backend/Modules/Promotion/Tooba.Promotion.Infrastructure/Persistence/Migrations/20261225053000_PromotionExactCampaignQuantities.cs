using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Preserve fourteen integer digits and six decimal places on exact authoring quantities.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261225053000_PromotionExactCampaignQuantities")]
public sealed class PromotionExactCampaignQuantities : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<decimal>(name: "repeat_step", table: "campaign_benefits", schema: "promotion",
            type: "numeric(20,6)", precision: 20, scale: 6, nullable: true,
            oldClrType: typeof(decimal), oldType: "numeric(18,4)", oldPrecision: 18, oldScale: 4, oldNullable: true);
        migrationBuilder.AlterColumn<decimal>(name: "quantity", table: "campaign_benefit_gift_items", schema: "promotion",
            type: "numeric(20,6)", precision: 20, scale: 6, nullable: false,
            oldClrType: typeof(decimal), oldType: "numeric(18,4)", oldPrecision: 18, oldScale: 4, oldNullable: false);
        migrationBuilder.AlterColumn<decimal>(name: "quantity_from", table: "campaign_benefit_tiers", schema: "promotion",
            type: "numeric(20,6)", precision: 20, scale: 6, nullable: true,
            oldClrType: typeof(decimal), oldType: "numeric(18,4)", oldPrecision: 18, oldScale: 4, oldNullable: true);
        migrationBuilder.AlterColumn<decimal>(name: "quantity_to", table: "campaign_benefit_tiers", schema: "promotion",
            type: "numeric(20,6)", precision: 20, scale: 6, nullable: true,
            oldClrType: typeof(decimal), oldType: "numeric(18,4)", oldPrecision: 18, oldScale: 4, oldNullable: true);
        migrationBuilder.AlterColumn<decimal>(name: "quantity", table: "campaign_benefit_tier_gifts", schema: "promotion",
            type: "numeric(20,6)", precision: 20, scale: 6, nullable: false,
            oldClrType: typeof(decimal), oldType: "numeric(18,4)", oldPrecision: 18, oldScale: 4, oldNullable: false);
        migrationBuilder.AlterColumn<decimal>(name: "quantity", table: "campaign_gift_commitments", schema: "promotion",
            type: "numeric(20,6)", precision: 20, scale: 6, nullable: false,
            oldClrType: typeof(decimal), oldType: "numeric(18,4)", oldPrecision: 18, oldScale: 4, oldNullable: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Reject lossy rollback rather than silently rounding financial or contract quantities.
        migrationBuilder.Sql("""
            DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.campaign_benefits WHERE repeat_step <> trunc(repeat_step, 4)
                UNION ALL SELECT 1 FROM promotion.campaign_benefit_gift_items WHERE quantity <> trunc(quantity, 4)
                UNION ALL SELECT 1 FROM promotion.campaign_benefit_tiers WHERE quantity_from <> trunc(quantity_from, 4)
                UNION ALL SELECT 1 FROM promotion.campaign_benefit_tiers WHERE quantity_to <> trunc(quantity_to, 4)
                UNION ALL SELECT 1 FROM promotion.campaign_benefit_tier_gifts WHERE quantity <> trunc(quantity, 4)
                UNION ALL SELECT 1 FROM promotion.campaign_gift_commitments WHERE quantity <> trunc(quantity, 4)) THEN
                RAISE EXCEPTION 'Exact campaign quantity would be lost by rollback';
            END IF;
            END $$;
            """);
        migrationBuilder.AlterColumn<decimal>(name: "repeat_step", table: "campaign_benefits", schema: "promotion",
            type: "numeric(18,4)", precision: 18, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "numeric(20,6)", oldPrecision: 20, oldScale: 6, oldNullable: true);
        migrationBuilder.AlterColumn<decimal>(name: "quantity", table: "campaign_benefit_gift_items", schema: "promotion",
            type: "numeric(18,4)", precision: 18, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "numeric(20,6)", oldPrecision: 20, oldScale: 6, oldNullable: false);
        migrationBuilder.AlterColumn<decimal>(name: "quantity_from", table: "campaign_benefit_tiers", schema: "promotion",
            type: "numeric(18,4)", precision: 18, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "numeric(20,6)", oldPrecision: 20, oldScale: 6, oldNullable: true);
        migrationBuilder.AlterColumn<decimal>(name: "quantity_to", table: "campaign_benefit_tiers", schema: "promotion",
            type: "numeric(18,4)", precision: 18, scale: 4, nullable: true,
            oldClrType: typeof(decimal), oldType: "numeric(20,6)", oldPrecision: 20, oldScale: 6, oldNullable: true);
        migrationBuilder.AlterColumn<decimal>(name: "quantity", table: "campaign_benefit_tier_gifts", schema: "promotion",
            type: "numeric(18,4)", precision: 18, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "numeric(20,6)", oldPrecision: 20, oldScale: 6, oldNullable: false);
        migrationBuilder.AlterColumn<decimal>(name: "quantity", table: "campaign_gift_commitments", schema: "promotion",
            type: "numeric(18,4)", precision: 18, scale: 4, nullable: false,
            oldClrType: typeof(decimal), oldType: "numeric(20,6)", oldPrecision: 20, oldScale: 6, oldNullable: false);
    }
}
