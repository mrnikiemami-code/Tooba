using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Independent exact physical limits on the existing revision-owned cap row.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261225054000_PromotionPhysicalBenefitCaps")]
public sealed class PromotionPhysicalBenefitCaps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>("quantity_amount", "campaign_benefit_caps", schema: "promotion",
            type: "numeric(20,6)", precision: 20, scale: 6, nullable: true);
        migrationBuilder.AddColumn<short>("quantity_precision", "campaign_benefit_caps", schema: "promotion",
            type: "smallint", nullable: true);
        migrationBuilder.DropCheckConstraint("ck_benefit_caps_unit", "campaign_benefit_caps", schema: "promotion");
        migrationBuilder.AddCheckConstraint("ck_benefit_caps_unit", "campaign_benefit_caps", "unit IN ('money','count','points','quantity')", schema: "promotion");
        migrationBuilder.AddCheckConstraint("ck_benefit_caps_quantity", "campaign_benefit_caps", "(unit = 'quantity' AND cap_amount IS NULL AND quantity_precision IS NOT NULL AND quantity_precision BETWEEN 0 AND 6 AND (quantity_amount IS NULL OR (quantity_amount >= 0 AND quantity_amount = trunc(quantity_amount, quantity_precision)))) OR (unit <> 'quantity' AND quantity_amount IS NULL AND quantity_precision IS NULL)", schema: "promotion");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Do not discard authored material. The old unit constraint will refuse any quantity row.
        migrationBuilder.DropCheckConstraint("ck_benefit_caps_quantity", "campaign_benefit_caps", schema: "promotion");
        migrationBuilder.DropCheckConstraint("ck_benefit_caps_unit", "campaign_benefit_caps", schema: "promotion");
        migrationBuilder.AddCheckConstraint("ck_benefit_caps_unit", "campaign_benefit_caps", "unit IN ('money','count','points')", schema: "promotion");
        migrationBuilder.DropColumn("quantity_amount", "campaign_benefit_caps", schema: "promotion");
        migrationBuilder.DropColumn("quantity_precision", "campaign_benefit_caps", schema: "promotion");
    }
}
