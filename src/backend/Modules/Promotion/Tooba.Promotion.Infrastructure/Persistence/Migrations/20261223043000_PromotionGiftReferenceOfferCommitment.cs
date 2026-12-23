using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Promotion.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Binds bundle gift rows to a reference Offer and freezes the confirmed gift financial
    /// basis (reference Offer price and partner shares) in immutable commitment tables.
    /// </summary>
    [DbContext(typeof(PromotionDbContext))]
    [Migration("20261223043000_PromotionGiftReferenceOfferCommitment")]
    public partial class PromotionGiftReferenceOfferCommitment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE promotion.campaign_benefit_gift_items DROP CONSTRAINT ck_gift_items_identity;
                ALTER TABLE promotion.campaign_benefit_gift_items ADD CONSTRAINT ck_gift_items_identity
                    CHECK (((row_kind = 'offer' AND offer_id IS NOT NULL AND bundle_id IS NULL AND bundle_revision IS NULL)
                        OR (row_kind = 'bundle' AND offer_id IS NOT NULL AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1))) NOT VALID;

                ALTER TABLE promotion.campaign_benefit_tier_gifts DROP CONSTRAINT ck_tier_gifts_identity;
                ALTER TABLE promotion.campaign_benefit_tier_gifts ADD CONSTRAINT ck_tier_gifts_identity
                    CHECK (((row_kind = 'offer' AND offer_id IS NOT NULL AND bundle_id IS NULL AND bundle_revision IS NULL)
                        OR (row_kind = 'bundle' AND offer_id IS NOT NULL AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1))) NOT VALID;

                CREATE TABLE promotion.campaign_gift_commitments (
                    commitment_id uuid NOT NULL,
                    revision_id uuid NOT NULL,
                    benefit_id uuid NOT NULL,
                    gift_item_id uuid NULL,
                    tier_gift_id uuid NULL,
                    row_kind character varying(8) NOT NULL,
                    reference_offer_id uuid NOT NULL,
                    bundle_id uuid NULL,
                    bundle_revision bigint NULL,
                    quantity numeric(18,4) NOT NULL,
                    supplier_party_id uuid NOT NULL,
                    authority character varying(16) NOT NULL,
                    plan_id uuid NOT NULL,
                    market character varying(16) NOT NULL,
                    currency character varying(3) NOT NULL,
                    sales_channel integer NOT NULL,
                    price_id uuid NOT NULL,
                    unit_price_minor bigint NOT NULL,
                    total_minor bigint NOT NULL,
                    customer_charge_minor bigint NOT NULL DEFAULT 0,
                    committed_at timestamp with time zone NOT NULL,
                    CONSTRAINT pk_campaign_gift_commitments PRIMARY KEY (commitment_id),
                    CONSTRAINT ck_gift_commitments_kind CHECK (row_kind IN ('offer','bundle')),
                    CONSTRAINT ck_gift_commitments_target CHECK ((gift_item_id IS NOT NULL AND tier_gift_id IS NULL) OR (gift_item_id IS NULL AND tier_gift_id IS NOT NULL)),
                    CONSTRAINT ck_gift_commitments_identity CHECK ((row_kind = 'offer' AND bundle_id IS NULL AND bundle_revision IS NULL) OR (row_kind = 'bundle' AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1)),
                    CONSTRAINT ck_gift_commitments_refs CHECK (commitment_id <> '00000000-0000-0000-0000-000000000000'::uuid AND revision_id <> '00000000-0000-0000-0000-000000000000'::uuid AND benefit_id <> '00000000-0000-0000-0000-000000000000'::uuid AND reference_offer_id <> '00000000-0000-0000-0000-000000000000'::uuid AND supplier_party_id <> '00000000-0000-0000-0000-000000000000'::uuid AND plan_id <> '00000000-0000-0000-0000-000000000000'::uuid AND price_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                    CONSTRAINT ck_gift_commitments_ids CHECK ((gift_item_id IS NULL OR gift_item_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (tier_gift_id IS NULL OR tier_gift_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (bundle_id IS NULL OR bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid)),
                    CONSTRAINT ck_gift_commitments_authority CHECK (authority IN ('marketplace','supplier')),
                    CONSTRAINT ck_gift_commitments_market CHECK (char_length(market) BETWEEN 1 AND 16 AND market = btrim(market)),
                    CONSTRAINT ck_gift_commitments_currency CHECK (currency ~ '^[A-Z]{3}$'),
                    CONSTRAINT ck_gift_commitments_channel CHECK (sales_channel BETWEEN 0 AND 5),
                    CONSTRAINT ck_gift_commitments_amounts CHECK (quantity > 0 AND unit_price_minor > 0 AND total_minor > 0 AND customer_charge_minor = 0),
                    CONSTRAINT fk_gift_commitments_revision FOREIGN KEY (revision_id) REFERENCES promotion.campaign_contract_revisions (revision_id) ON DELETE CASCADE,
                    CONSTRAINT fk_gift_commitments_benefit FOREIGN KEY (benefit_id) REFERENCES promotion.campaign_benefits (benefit_id) ON DELETE CASCADE,
                    CONSTRAINT fk_gift_commitments_gift_item FOREIGN KEY (gift_item_id) REFERENCES promotion.campaign_benefit_gift_items (gift_item_id) ON DELETE CASCADE,
                    CONSTRAINT fk_gift_commitments_tier_gift FOREIGN KEY (tier_gift_id) REFERENCES promotion.campaign_benefit_tier_gifts (tier_gift_id) ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX ux_gift_commitments_gift_item ON promotion.campaign_gift_commitments (gift_item_id) WHERE gift_item_id IS NOT NULL;
                CREATE UNIQUE INDEX ux_gift_commitments_tier_gift ON promotion.campaign_gift_commitments (tier_gift_id) WHERE tier_gift_id IS NOT NULL;
                CREATE INDEX ix_gift_commitments_revision ON promotion.campaign_gift_commitments (revision_id);
                CREATE INDEX ix_gift_commitments_benefit ON promotion.campaign_gift_commitments (revision_id, benefit_id);

                CREATE TABLE promotion.campaign_gift_commitment_shares (
                    share_id uuid NOT NULL,
                    commitment_id uuid NOT NULL,
                    revision_id uuid NOT NULL,
                    allocation_id uuid NOT NULL,
                    allocation_order integer NOT NULL,
                    party_type character varying(16) NOT NULL,
                    party_id uuid NULL,
                    share_bps integer NOT NULL,
                    share_amount_minor bigint NOT NULL,
                    CONSTRAINT pk_campaign_gift_commitment_shares PRIMARY KEY (share_id),
                    CONSTRAINT ck_gift_commitment_shares_order CHECK (allocation_order >= 0),
                    CONSTRAINT ck_gift_commitment_shares_type CHECK (party_type IN ('platform','seller','partner')),
                    CONSTRAINT ck_gift_commitment_shares_party CHECK (party_id IS NULL OR party_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                    CONSTRAINT ck_gift_commitment_shares_bps CHECK (share_bps BETWEEN 0 AND 10000),
                    CONSTRAINT ck_gift_commitment_shares_amount CHECK (share_amount_minor >= 0),
                    CONSTRAINT fk_gift_commitment_shares_commitment FOREIGN KEY (commitment_id) REFERENCES promotion.campaign_gift_commitments (commitment_id) ON DELETE CASCADE,
                    CONSTRAINT fk_gift_commitment_shares_revision FOREIGN KEY (revision_id) REFERENCES promotion.campaign_contract_revisions (revision_id) ON DELETE CASCADE,
                    CONSTRAINT fk_gift_commitment_shares_allocation FOREIGN KEY (allocation_id) REFERENCES promotion.campaign_funding_allocations (allocation_id) ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX ux_gift_commitment_shares_alloc ON promotion.campaign_gift_commitment_shares (commitment_id, allocation_id);
                CREATE UNIQUE INDEX ux_gift_commitment_shares_order ON promotion.campaign_gift_commitment_shares (commitment_id, allocation_order);
                CREATE INDEX ix_gift_commitment_shares_revision ON promotion.campaign_gift_commitment_shares (revision_id);

                CREATE OR REPLACE FUNCTION promotion.fn_gift_commitment_guard() RETURNS trigger
                LANGUAGE plpgsql AS $$
                DECLARE
                    st text;
                    confirmed_at_value timestamp with time zone;
                    transition_exists boolean;
                BEGIN
                    IF TG_OP <> 'INSERT' THEN
                        RAISE EXCEPTION 'gift commitments are immutable' USING ERRCODE = '23514';
                    END IF;
                    SELECT lifecycle, confirmed_at INTO st, confirmed_at_value
                    FROM promotion.campaign_contract_revisions WHERE revision_id = NEW.revision_id;
                    IF st IS DISTINCT FROM 'confirmed' THEN
                        RAISE EXCEPTION 'gift commitment requires a confirmed contract revision' USING ERRCODE = '23514';
                    END IF;
                    SELECT EXISTS (
                        SELECT 1 FROM promotion.campaign_contract_transitions
                        WHERE revision_id = NEW.revision_id
                          AND from_status = 'draft'
                          AND to_status = 'confirmed'
                          AND occurred_at = confirmed_at_value
                    ) INTO transition_exists;
                    IF NOT transition_exists THEN
                        RAISE EXCEPTION 'gift commitment requires a draft to confirmed transition' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                $$;

                CREATE OR REPLACE FUNCTION promotion.fn_gift_commitment_share_guard() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP <> 'INSERT' THEN
                        RAISE EXCEPTION 'gift commitment shares are immutable' USING ERRCODE = '23514';
                    END IF;
                    IF NOT EXISTS (
                        SELECT 1 FROM promotion.campaign_gift_commitments
                        WHERE commitment_id = NEW.commitment_id AND revision_id = NEW.revision_id
                    ) THEN
                        RAISE EXCEPTION 'gift commitment share requires its parent commitment' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER trg_gift_commitments_guard
                    BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_gift_commitments
                    FOR EACH ROW EXECUTE FUNCTION promotion.fn_gift_commitment_guard();
                CREATE TRIGGER trg_gift_commitment_shares_guard
                    BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_gift_commitment_shares
                    FOR EACH ROW EXECUTE FUNCTION promotion.fn_gift_commitment_share_guard();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_gift_commitment_shares_guard ON promotion.campaign_gift_commitment_shares;
                DROP TRIGGER IF EXISTS trg_gift_commitments_guard ON promotion.campaign_gift_commitments;
                DROP FUNCTION IF EXISTS promotion.fn_gift_commitment_share_guard() CASCADE;
                DROP FUNCTION IF EXISTS promotion.fn_gift_commitment_guard() CASCADE;

                DROP TABLE IF EXISTS promotion.campaign_gift_commitment_shares;
                DROP TABLE IF EXISTS promotion.campaign_gift_commitments;

                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM promotion.campaign_benefit_gift_items WHERE row_kind = 'bundle' AND offer_id IS NOT NULL)
                       OR EXISTS (SELECT 1 FROM promotion.campaign_benefit_tier_gifts WHERE row_kind = 'bundle' AND offer_id IS NOT NULL) THEN
                        RAISE EXCEPTION 'cannot restore gift identity constraints while bundle reference offers exist';
                    END IF;
                END $$;

                ALTER TABLE promotion.campaign_benefit_gift_items DROP CONSTRAINT ck_gift_items_identity;
                ALTER TABLE promotion.campaign_benefit_gift_items ADD CONSTRAINT ck_gift_items_identity
                    CHECK (((row_kind = 'offer' AND offer_id IS NOT NULL AND bundle_id IS NULL AND bundle_revision IS NULL)
                        OR (row_kind = 'bundle' AND offer_id IS NULL AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1)));

                ALTER TABLE promotion.campaign_benefit_tier_gifts DROP CONSTRAINT ck_tier_gifts_identity;
                ALTER TABLE promotion.campaign_benefit_tier_gifts ADD CONSTRAINT ck_tier_gifts_identity
                    CHECK (((row_kind = 'offer' AND offer_id IS NOT NULL AND bundle_id IS NULL AND bundle_revision IS NULL)
                        OR (row_kind = 'bundle' AND offer_id IS NULL AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1)));
                """);
        }
    }
}
