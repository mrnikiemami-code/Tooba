using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>Additive discriminator; no conversion of existing legacy rows.</summary>
    public partial class PromotionAuthoringRuleSchema : Migration
    {
/// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>("rule_schema_version", "promotions", schema: "promotion",
                type: "smallint", nullable: false, defaultValue: (short)0);
            migrationBuilder.AddCheckConstraint("ck_promotions_rule_schema_version", "promotions",
                "rule_schema_version IN (0,1) AND (rule_schema_version = 0 OR status = 'Draft')", schema: "promotion");
        }

/// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM promotion.promotions WHERE rule_schema_version <> 0) THEN
                        RAISE EXCEPTION 'Cannot downgrade while composable promotion drafts exist';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropCheckConstraint("ck_promotions_rule_schema_version", "promotions", schema: "promotion");
            migrationBuilder.DropColumn("rule_schema_version", "promotions", schema: "promotion");
        }
    }
}
