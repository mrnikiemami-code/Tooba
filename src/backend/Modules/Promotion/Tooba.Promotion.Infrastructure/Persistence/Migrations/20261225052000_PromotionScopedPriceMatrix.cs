using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Preserves the legacy explicit target shape while adding the revision-owned Items matrix binding.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261225052000_PromotionScopedPriceMatrix")]
public sealed class PromotionScopedPriceMatrix : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("set_price_scope_mode", "campaign_benefits",
            schema: "promotion", type: "character varying(16)", maxLength: 16, nullable: true);
        migrationBuilder.AddColumn<string>("set_price_scope_binding", "campaign_benefits",
            schema: "promotion", type: "character varying(64)", maxLength: 64, nullable: true);
        migrationBuilder.AddCheckConstraint("ck_cb_scoped_price_matrix", "campaign_benefits",
            "(set_price_scope_mode IS NULL AND set_price_scope_binding IS NULL) OR (set_price_scope_mode IS NOT NULL AND set_price_scope_mode = 'items' AND set_price_scope_binding IS NOT NULL AND set_price_scope_binding ~ '^[a-f0-9]{64}$' AND form = 'single' AND family IS NOT NULL AND family = 'set_price' AND set_price_variant IS NOT NULL AND set_price_variant = 'unit')", schema: "promotion");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("ck_cb_scoped_price_matrix", "campaign_benefits", schema: "promotion");
        migrationBuilder.DropColumn("set_price_scope_binding", "campaign_benefits", schema: "promotion");
        migrationBuilder.DropColumn("set_price_scope_mode", "campaign_benefits", schema: "promotion");
    }
}
