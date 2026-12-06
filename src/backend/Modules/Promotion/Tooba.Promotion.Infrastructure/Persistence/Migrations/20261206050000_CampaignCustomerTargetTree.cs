using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Stores bounded campaign-level audience topology without changing rule-version trees or bulk membership.</summary>
public partial class CampaignCustomerTargetTree : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(name: "campaign_customer_target_trees", schema: "promotion",
            columns: table => new
            {
                campaign_id = table.Column<Guid>(type: "uuid", nullable: false),
                definition_json = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_campaign_customer_target_trees", x => x.campaign_id);
                table.ForeignKey("fk_campaign_customer_target_tree_campaign", x => x.campaign_id,
                    principalSchema: "promotion", principalTable: "commercial_campaigns",
                    principalColumn: "campaign_id", onDelete: ReferentialAction.Restrict);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            LOCK TABLE promotion.campaign_customer_target_trees IN ACCESS EXCLUSIVE MODE;
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM promotion.campaign_customer_target_trees) THEN
                    RAISE EXCEPTION 'Cannot downgrade while authored campaign customer trees exist';
                END IF;
            END $$;
            """);
        migrationBuilder.DropTable("campaign_customer_target_trees", schema: "promotion");
    }
}
