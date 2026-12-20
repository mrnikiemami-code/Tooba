using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Promotion.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>Campaign confirmation state and the durable seller participation-request ledger.</summary>
    [DbContext(typeof(PromotionDbContext))]
    [Migration("20261220001752_PromotionCampaignParticipation")]
    public partial class PromotionCampaignParticipation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing campaigns predate confirmation and are all authoring drafts; the temporary default
            // backfills them to 'draft' so the status check constraint holds for the whole table, then the
            // default is dropped so the domain remains the sole authority over the lifecycle value.
            migrationBuilder.Sql("""
                ALTER TABLE promotion.commercial_campaigns ADD COLUMN confirmed_revision bigint NULL;
                ALTER TABLE promotion.commercial_campaigns ADD COLUMN participation_deadline timestamp with time zone NULL;
                ALTER TABLE promotion.commercial_campaigns ADD COLUMN participation_fingerprint character varying(128) NULL;
                ALTER TABLE promotion.commercial_campaigns ADD COLUMN status character varying(16) NOT NULL DEFAULT 'draft';
                ALTER TABLE promotion.commercial_campaigns ALTER COLUMN status DROP DEFAULT;
                ALTER TABLE promotion.commercial_campaigns ADD CONSTRAINT ck_commercial_campaigns_status CHECK (status IN ('draft','confirmed'));
                ALTER TABLE promotion.commercial_campaigns ADD CONSTRAINT ck_commercial_campaigns_confirm CHECK ((status = 'draft' AND confirmed_revision IS NULL AND participation_deadline IS NULL AND participation_fingerprint IS NULL) OR (status = 'confirmed' AND confirmed_revision IS NOT NULL AND confirmed_revision <= revision AND participation_deadline IS NOT NULL AND participation_deadline < effective_from AND participation_fingerprint IS NOT NULL));

                CREATE TABLE promotion.campaign_participation_requests (
                    request_id uuid NOT NULL,
                    campaign_id uuid NOT NULL,
                    campaign_revision bigint NOT NULL,
                    seller_party_id uuid NOT NULL,
                    roles character varying(64) NOT NULL,
                    status character varying(16) NOT NULL,
                    response_deadline timestamp with time zone NOT NULL,
                    terms_fingerprint character varying(128) NOT NULL,
                    campaign_name character varying(256) NOT NULL,
                    effective_from timestamp with time zone NOT NULL,
                    effective_to timestamp with time zone NULL,
                    created_at timestamp with time zone NOT NULL,
                    responded_at timestamp with time zone NULL,
                    CONSTRAINT pk_campaign_participation_requests PRIMARY KEY (request_id),
                    CONSTRAINT ck_campaign_participation_requests_revision CHECK (campaign_revision >= 1),
                    CONSTRAINT ck_campaign_participation_requests_seller CHECK (seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                    CONSTRAINT ck_campaign_participation_requests_status CHECK (status IN ('pending','accepted','declined','expired','superseded')),
                    CONSTRAINT ck_campaign_participation_requests_response CHECK ((status = 'pending' AND responded_at IS NULL) OR (status <> 'pending' AND responded_at IS NOT NULL)),
                    CONSTRAINT fk_campaign_participation_requests_campaigns FOREIGN KEY (campaign_id) REFERENCES promotion.commercial_campaigns (campaign_id) ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX ux_campaign_participation_requests_recipient ON promotion.campaign_participation_requests (campaign_id, campaign_revision, seller_party_id);
                CREATE INDEX ix_campaign_participation_requests_seller ON promotion.campaign_participation_requests (seller_party_id, created_at);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TABLE promotion.campaign_participation_requests;
                ALTER TABLE promotion.commercial_campaigns DROP CONSTRAINT ck_commercial_campaigns_confirm;
                ALTER TABLE promotion.commercial_campaigns DROP CONSTRAINT ck_commercial_campaigns_status;
                ALTER TABLE promotion.commercial_campaigns DROP COLUMN status;
                ALTER TABLE promotion.commercial_campaigns DROP COLUMN participation_fingerprint;
                ALTER TABLE promotion.commercial_campaigns DROP COLUMN participation_deadline;
                ALTER TABLE promotion.commercial_campaigns DROP COLUMN confirmed_revision;
                """);
        }
    }
}
