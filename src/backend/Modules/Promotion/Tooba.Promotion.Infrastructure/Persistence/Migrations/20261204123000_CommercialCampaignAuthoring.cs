using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>Adds the economic campaign parent without reparenting legacy or standalone rules.</summary>
    public partial class CommercialCampaignAuthoring : Migration
    {
/// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "commercial_campaigns", schema: "promotion",
                columns: table => new
                {
                    campaign_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seller_party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_commercial_campaigns", x => x.campaign_id);
                    table.CheckConstraint("ck_commercial_campaigns_revision", "revision >= 1");
                    table.CheckConstraint("ck_commercial_campaigns_window", "effective_to IS NULL OR effective_to > effective_from");
                    table.CheckConstraint("ck_commercial_campaigns_owner", "seller_party_id IS NULL OR seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                });
            migrationBuilder.CreateIndex("ix_commercial_campaigns_owner", "commercial_campaigns",
                new[] { "seller_party_id", "campaign_id" }, schema: "promotion");
            migrationBuilder.AddColumn<Guid>("campaign_id", "promotions", schema: "promotion", type: "uuid", nullable: true);
            migrationBuilder.AddCheckConstraint("ck_promotions_campaign_draft", "promotions",
                "campaign_id IS NULL OR rule_schema_version = 1", schema: "promotion");
            migrationBuilder.CreateIndex("ix_promotions_campaign_rule", "promotions",
                new[] { "campaign_id", "promotion_id" }, schema: "promotion");
            migrationBuilder.AddForeignKey("fk_promotions_commercial_campaigns", "promotions", "campaign_id",
                principalSchema: "promotion", principalTable: "commercial_campaigns", principalColumn: "campaign_id",
                schema: "promotion", onDelete: ReferentialAction.Restrict);
        }

/// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM promotion.commercial_campaigns) THEN
                        RAISE EXCEPTION 'Cannot downgrade while commercial campaign drafts exist';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropForeignKey("fk_promotions_commercial_campaigns", "promotions", schema: "promotion");
            migrationBuilder.DropIndex("ix_promotions_campaign_rule", "promotions", schema: "promotion");
            migrationBuilder.DropCheckConstraint("ck_promotions_campaign_draft", "promotions", schema: "promotion");
            migrationBuilder.DropColumn("campaign_id", "promotions", schema: "promotion");
            migrationBuilder.DropTable("commercial_campaigns", schema: "promotion");
        }
    }
}
