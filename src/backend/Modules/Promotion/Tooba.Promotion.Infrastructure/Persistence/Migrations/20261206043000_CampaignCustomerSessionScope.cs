using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Binds new customer edit sessions to their authorized directory population.</summary>
public partial class CampaignCustomerSessionScope : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "directory_scope_fingerprint", schema: "promotion",
            table: "campaign_customer_edit_sessions", type: "character varying(64)", maxLength: 64, nullable: true);
        migrationBuilder.AddCheckConstraint("ck_campaign_customer_edit_directory_scope", "campaign_customer_edit_sessions",
            "directory_scope_fingerprint IS NULL OR directory_scope_fingerprint ~ '^[0-9A-F]{64}$'", schema: "promotion");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            LOCK TABLE promotion.campaign_customer_edit_sessions IN ACCESS EXCLUSIVE MODE;
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM promotion.campaign_customer_edit_sessions WHERE directory_scope_fingerprint IS NOT NULL) THEN
                    RAISE EXCEPTION 'Cannot downgrade while bound campaign customer sessions exist';
                END IF;
            END $$;
            """);
        migrationBuilder.DropCheckConstraint("ck_campaign_customer_edit_directory_scope", "campaign_customer_edit_sessions", schema: "promotion");
        migrationBuilder.DropColumn("directory_scope_fingerprint", "campaign_customer_edit_sessions", schema: "promotion");
    }
}
