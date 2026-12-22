using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Promotion.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>Adds the explicit seller exclusion status to the participation request ledger.</summary>
    [DbContext(typeof(PromotionDbContext))]
    [Migration("20261222030000_PromotionParticipationExclusion")]
    public partial class PromotionParticipationExclusion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE promotion.campaign_participation_requests DROP CONSTRAINT ck_campaign_participation_requests_status;
                ALTER TABLE promotion.campaign_participation_requests ADD CONSTRAINT ck_campaign_participation_requests_status CHECK (status IN ('pending','accepted','declined','expired','superseded','excluded'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM promotion.campaign_participation_requests WHERE status = 'excluded') THEN
                        RAISE EXCEPTION 'cannot restore participation status constraint while excluded rows exist';
                    END IF;
                    ALTER TABLE promotion.campaign_participation_requests DROP CONSTRAINT ck_campaign_participation_requests_status;
                    ALTER TABLE promotion.campaign_participation_requests ADD CONSTRAINT ck_campaign_participation_requests_status CHECK (status IN ('pending','accepted','declined','expired','superseded'));
                END $$;
                """);
        }
    }
}
