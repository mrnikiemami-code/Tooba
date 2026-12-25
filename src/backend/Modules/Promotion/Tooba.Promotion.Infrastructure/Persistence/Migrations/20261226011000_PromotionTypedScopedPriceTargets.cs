using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Add exact bundle revision identity to the existing matrix targets, preserving historic Offers.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261226011000_PromotionTypedScopedPriceTargets")]
public sealed class PromotionTypedScopedPriceTargets : Migration
{
    private const string Table = "campaign_benefit_set_price_targets";
    private const string Schema = "promotion";
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("ck_sp_targets_offer", Table, schema: Schema);
        migrationBuilder.AlterColumn<Guid>("offer_id", Table, schema: Schema, type: "uuid",
            nullable: true, oldClrType: typeof(Guid), oldType: "uuid");
        migrationBuilder.AddColumn<Guid>("bundle_id", Table, schema: Schema, type: "uuid", nullable: true);
        migrationBuilder.AddColumn<long>("bundle_revision", Table, schema: Schema, type: "bigint", nullable: true);
        migrationBuilder.AddColumn<string>("target_kind", Table, schema: Schema, type: "character varying(8)", maxLength: 8, nullable: true);
        migrationBuilder.AddCheckConstraint("ck_sp_targets_offer", Table,
            "((target_kind IS NULL OR target_kind = 'offer') AND offer_id IS NOT NULL AND offer_id <> '00000000-0000-0000-0000-000000000000'::uuid AND bundle_id IS NULL AND bundle_revision IS NULL) OR (target_kind IS NOT NULL AND target_kind = 'bundle' AND offer_id IS NULL AND bundle_id IS NOT NULL AND bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid AND bundle_revision IS NOT NULL AND bundle_revision > 0)", schema: Schema);
        migrationBuilder.CreateIndex("ux_sp_targets_benefit_bundle", Table,
            new[] { "benefit_id", "bundle_id", "bundle_revision" }, schema: Schema, unique: true);
    }
    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Never coerce or delete immutable bundle contract rows to force a legacy schema.
        migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM promotion.campaign_benefit_set_price_targets WHERE target_kind = 'bundle') THEN RAISE EXCEPTION 'Bundle target rows cannot be downgraded'; END IF; END $$;");
        migrationBuilder.DropIndex("ux_sp_targets_benefit_bundle", Table, schema: Schema);
        migrationBuilder.DropCheckConstraint("ck_sp_targets_offer", Table, schema: Schema);
        migrationBuilder.DropColumn("target_kind", Table, schema: Schema);
        migrationBuilder.DropColumn("bundle_revision", Table, schema: Schema);
        migrationBuilder.DropColumn("bundle_id", Table, schema: Schema);
        migrationBuilder.AlterColumn<Guid>("offer_id", Table, schema: Schema, type: "uuid",
            nullable: false, oldClrType: typeof(Guid), oldType: "uuid", oldNullable: true);
        migrationBuilder.AddCheckConstraint("ck_sp_targets_offer", Table, "offer_id <> '00000000-0000-0000-0000-000000000000'::uuid", schema: Schema);
    }
}
