using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Owner release lock: at most one campaign membership per economic claim.
/// No historical rows are modified; pre-existing multiple memberships require owner reconciliation.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261229124000_PromotionSingleCampaignClaim")]
public sealed class PromotionSingleCampaignClaim : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE UNIQUE INDEX ux_pcc_single_campaign ON promotion.promotion_claim_campaigns (claim_id);
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.promotion_claim_campaigns)
            THEN RAISE EXCEPTION 'Explicit owner approval required before changing single campaign claim restriction with existing evidence' USING ERRCODE = '23514';
            END IF;
        END $$;
        DROP INDEX promotion.ux_pcc_single_campaign;
        """);
}
