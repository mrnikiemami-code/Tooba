using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Additive seller gift replacement permission, proposal ledger and append-only agreement tables.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261226030000_PromotionSellerGiftReplacement")]
public sealed class PromotionSellerGiftReplacement : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE promotion.campaign_contract_revisions
                ADD COLUMN allow_seller_gift_replacement boolean NOT NULL DEFAULT false;

            CREATE OR REPLACE FUNCTION promotion.fn_contract_revision_guard() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    IF NEW.lifecycle <> 'draft' THEN
                        RAISE EXCEPTION 'campaign contract revision must be created as draft';
                    END IF;
                    RETURN NEW;
                END IF;
                IF TG_OP = 'DELETE' THEN
                    IF OLD.lifecycle <> 'draft' THEN
                        RAISE EXCEPTION 'campaign contract revision % is immutable after draft', OLD.revision_id USING ERRCODE = '23514';
                    END IF;
                    RETURN OLD;
                END IF;
                IF OLD.lifecycle <> 'draft' THEN
                    IF NEW.campaign_id IS DISTINCT FROM OLD.campaign_id
                       OR NEW.revision_number IS DISTINCT FROM OLD.revision_number
                       OR NEW.contract_version IS DISTINCT FROM OLD.contract_version
                       OR NEW.name IS DISTINCT FROM OLD.name
                       OR NEW.seller_party_id IS DISTINCT FROM OLD.seller_party_id
                       OR NEW.market IS DISTINCT FROM OLD.market
                       OR NEW.currency IS DISTINCT FROM OLD.currency
                       OR NEW.effective_from IS DISTINCT FROM OLD.effective_from
                       OR NEW.effective_to IS DISTINCT FROM OLD.effective_to
                       OR NEW.participation_deadline IS DISTINCT FROM OLD.participation_deadline
                       OR NEW.terms_fingerprint IS DISTINCT FROM OLD.terms_fingerprint
                       OR NEW.localized_names_json IS DISTINCT FROM OLD.localized_names_json
                       OR NEW.description IS DISTINCT FROM OLD.description
                       OR NEW.combinable_with_campaigns IS DISTINCT FROM OLD.combinable_with_campaigns
                       OR NEW.allow_seller_gift_replacement IS DISTINCT FROM OLD.allow_seller_gift_replacement THEN
                        RAISE EXCEPTION 'campaign contract revision % material terms are immutable after draft', OLD.revision_id USING ERRCODE = '23514';
                    END IF;
                END IF;
                IF OLD.lifecycle IS DISTINCT FROM NEW.lifecycle THEN
                    IF NOT (
                        (OLD.lifecycle = 'draft' AND NEW.lifecycle IN ('confirmed','withdrawn'))
                        OR (OLD.lifecycle = 'confirmed' AND NEW.lifecycle IN ('published','superseded','withdrawn'))
                        OR (OLD.lifecycle = 'published' AND NEW.lifecycle IN ('active','expired','withdrawn','superseded'))
                        OR (OLD.lifecycle = 'active' AND NEW.lifecycle IN ('expired','withdrawn','superseded'))
                    ) THEN
                        RAISE EXCEPTION 'campaign contract revision % lifecycle transition % -> % is not allowed', OLD.revision_id, OLD.lifecycle, NEW.lifecycle USING ERRCODE = '23514';
                    END IF;
                END IF;
                RETURN NEW;
            END;
            $$;

            CREATE TABLE promotion.campaign_gift_replacement_proposals (
                proposal_id uuid NOT NULL,
                request_id uuid NOT NULL,
                campaign_id uuid NOT NULL,
                campaign_revision bigint NOT NULL,
                revision_id uuid NOT NULL,
                terms_fingerprint character varying(64) NOT NULL,
                original_terms_fingerprint character varying(64) NOT NULL,
                proposed_terms_fingerprint character varying(64) NOT NULL,
                seller_party_id uuid NOT NULL,
                proposal_version integer NOT NULL,
                status character varying(16) NOT NULL,
                benefit_id uuid NOT NULL,
                tier_id uuid NULL,
                gift_item_id uuid NULL,
                tier_gift_id uuid NULL,
                original_row_kind character varying(8) NOT NULL,
                original_reference_offer_id uuid NOT NULL,
                original_bundle_id uuid NULL,
                original_bundle_revision bigint NULL,
                proposed_row_kind character varying(8) NOT NULL,
                proposed_reference_offer_id uuid NOT NULL,
                proposed_bundle_id uuid NULL,
                proposed_bundle_revision bigint NULL,
                quantity numeric(20,6) NOT NULL,
                authority character varying(16) NOT NULL,
                plan_id uuid NOT NULL,
                market character varying(16) NOT NULL,
                currency character varying(3) NOT NULL,
                currency_decimal_places integer NOT NULL,
                sales_channel integer NOT NULL,
                proposed_price_id uuid NOT NULL,
                proposed_unit_price_minor bigint NOT NULL,
                proposed_total_minor bigint NOT NULL,
                customer_charge_minor bigint NOT NULL,
                original_terms_json jsonb NOT NULL,
                proposed_terms_json jsonb NOT NULL,
                response_deadline timestamp with time zone NOT NULL,
                submitted_by_party_id uuid NOT NULL,
                submitted_at timestamp with time zone NOT NULL,
                decided_by_actor_id uuid NULL,
                decided_at timestamp with time zone NULL,
                version integer NOT NULL,
                CONSTRAINT pk_campaign_gift_replacement_proposals PRIMARY KEY (proposal_id),
                CONSTRAINT ck_gift_replacement_proposals_version CHECK (campaign_revision >= 1 AND proposal_version >= 1 AND version >= 1),
                CONSTRAINT ck_gift_replacement_proposals_status CHECK (status IN ('pending','approved','rejected','withdrawn','invalidated')),
                CONSTRAINT ck_gift_replacement_proposals_kind CHECK (original_row_kind IN ('offer','bundle') AND proposed_row_kind IN ('offer','bundle')),
                CONSTRAINT ck_gift_replacement_proposals_target CHECK ((gift_item_id IS NOT NULL AND tier_gift_id IS NULL AND tier_id IS NULL) OR (gift_item_id IS NULL AND tier_gift_id IS NOT NULL AND tier_id IS NOT NULL)),
                CONSTRAINT ck_gift_replacement_proposals_original_identity CHECK ((original_row_kind = 'offer' AND original_bundle_id IS NULL AND original_bundle_revision IS NULL) OR (original_row_kind = 'bundle' AND original_bundle_id IS NOT NULL AND original_bundle_revision IS NOT NULL AND original_bundle_revision >= 1)),
                CONSTRAINT ck_gift_replacement_proposals_proposed_identity CHECK ((proposed_row_kind = 'offer' AND proposed_bundle_id IS NULL AND proposed_bundle_revision IS NULL) OR (proposed_row_kind = 'bundle' AND proposed_bundle_id IS NOT NULL AND proposed_bundle_revision IS NOT NULL AND proposed_bundle_revision >= 1)),
                CONSTRAINT ck_gift_replacement_proposals_refs CHECK (proposal_id <> '00000000-0000-0000-0000-000000000000'::uuid AND request_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND revision_id <> '00000000-0000-0000-0000-000000000000'::uuid AND seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid AND benefit_id <> '00000000-0000-0000-0000-000000000000'::uuid AND original_reference_offer_id <> '00000000-0000-0000-0000-000000000000'::uuid AND proposed_reference_offer_id <> '00000000-0000-0000-0000-000000000000'::uuid AND plan_id <> '00000000-0000-0000-0000-000000000000'::uuid AND proposed_price_id <> '00000000-0000-0000-0000-000000000000'::uuid AND submitted_by_party_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                CONSTRAINT ck_gift_replacement_proposals_authority CHECK (authority IN ('marketplace','supplier')),
                CONSTRAINT ck_gift_replacement_proposals_market CHECK (char_length(market) BETWEEN 1 AND 16 AND market = btrim(market)),
                CONSTRAINT ck_gift_replacement_proposals_currency CHECK (currency ~ '^[A-Z]{3}$'),
                CONSTRAINT ck_gift_replacement_proposals_scale CHECK (currency_decimal_places BETWEEN 0 AND 4 AND sales_channel BETWEEN 0 AND 5),
                CONSTRAINT ck_gift_replacement_proposals_amounts CHECK (quantity > 0 AND proposed_unit_price_minor > 0 AND proposed_total_minor > 0 AND customer_charge_minor = 0),
                CONSTRAINT ck_gift_replacement_proposals_fingerprints CHECK (terms_fingerprint ~ '^[0-9a-f]{64}$' AND original_terms_fingerprint ~ '^[0-9a-f]{64}$' AND proposed_terms_fingerprint ~ '^[0-9a-f]{64}$'),
                CONSTRAINT ck_gift_replacement_proposals_timestamps CHECK (response_deadline > submitted_at AND (decided_at IS NULL OR decided_at >= submitted_at)),
                CONSTRAINT fk_gift_replacement_proposals_revision FOREIGN KEY (revision_id) REFERENCES promotion.campaign_contract_revisions (revision_id) ON DELETE CASCADE,
                CONSTRAINT fk_gift_replacement_proposals_request FOREIGN KEY (request_id) REFERENCES promotion.campaign_participation_requests (request_id) ON DELETE CASCADE,
                CONSTRAINT fk_gift_replacement_proposals_benefit FOREIGN KEY (benefit_id) REFERENCES promotion.campaign_benefits (benefit_id) ON DELETE CASCADE,
                CONSTRAINT fk_gift_replacement_proposals_gift_item FOREIGN KEY (gift_item_id) REFERENCES promotion.campaign_benefit_gift_items (gift_item_id) ON DELETE CASCADE,
                CONSTRAINT fk_gift_replacement_proposals_tier_gift FOREIGN KEY (tier_gift_id) REFERENCES promotion.campaign_benefit_tier_gifts (tier_gift_id) ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX ux_gift_replacement_proposals_request_version ON promotion.campaign_gift_replacement_proposals (request_id, proposal_version);
            CREATE UNIQUE INDEX ux_gift_replacement_proposals_pending ON promotion.campaign_gift_replacement_proposals (request_id) WHERE status = 'pending';
            CREATE INDEX ix_gift_replacement_proposals_revision ON promotion.campaign_gift_replacement_proposals (revision_id);
            CREATE INDEX ix_gift_replacement_proposals_campaign_seller ON promotion.campaign_gift_replacement_proposals (campaign_id, campaign_revision, seller_party_id);
            CREATE INDEX ix_campaign_gift_replacement_proposals_benefit_id ON promotion.campaign_gift_replacement_proposals (benefit_id);
            CREATE INDEX ix_campaign_gift_replacement_proposals_gift_item_id ON promotion.campaign_gift_replacement_proposals (gift_item_id);
            CREATE INDEX ix_campaign_gift_replacement_proposals_tier_gift_id ON promotion.campaign_gift_replacement_proposals (tier_gift_id);

            CREATE TABLE promotion.campaign_gift_replacement_agreements (
                agreement_id uuid NOT NULL,
                proposal_id uuid NOT NULL,
                request_id uuid NOT NULL,
                campaign_id uuid NOT NULL,
                campaign_revision bigint NOT NULL,
                revision_id uuid NOT NULL,
                terms_fingerprint character varying(64) NOT NULL,
                original_terms_fingerprint character varying(64) NOT NULL,
                proposed_terms_fingerprint character varying(64) NOT NULL,
                seller_party_id uuid NOT NULL,
                proposal_version integer NOT NULL,
                benefit_id uuid NOT NULL,
                tier_id uuid NULL,
                gift_item_id uuid NULL,
                tier_gift_id uuid NULL,
                row_kind character varying(8) NOT NULL,
                reference_offer_id uuid NOT NULL,
                bundle_id uuid NULL,
                bundle_revision bigint NULL,
                quantity numeric(20,6) NOT NULL,
                authority character varying(16) NOT NULL,
                plan_id uuid NOT NULL,
                market character varying(16) NOT NULL,
                currency character varying(3) NOT NULL,
                currency_decimal_places integer NOT NULL,
                sales_channel integer NOT NULL,
                price_id uuid NOT NULL,
                unit_price_minor bigint NOT NULL,
                total_minor bigint NOT NULL,
                customer_charge_minor bigint NOT NULL,
                original_terms_json jsonb NOT NULL,
                proposed_terms_json jsonb NOT NULL,
                approved_by_actor_id uuid NOT NULL,
                approved_at timestamp with time zone NOT NULL,
                CONSTRAINT pk_campaign_gift_replacement_agreements PRIMARY KEY (agreement_id),
                CONSTRAINT ck_gift_replacement_agreements_version CHECK (campaign_revision >= 1 AND proposal_version >= 1),
                CONSTRAINT ck_gift_replacement_agreements_kind CHECK (row_kind IN ('offer','bundle')),
                CONSTRAINT ck_gift_replacement_agreements_target CHECK ((gift_item_id IS NOT NULL AND tier_gift_id IS NULL AND tier_id IS NULL) OR (gift_item_id IS NULL AND tier_gift_id IS NOT NULL AND tier_id IS NOT NULL)),
                CONSTRAINT ck_gift_replacement_agreements_identity CHECK ((row_kind = 'offer' AND bundle_id IS NULL AND bundle_revision IS NULL) OR (row_kind = 'bundle' AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1)),
                CONSTRAINT ck_gift_replacement_agreements_refs CHECK (agreement_id <> '00000000-0000-0000-0000-000000000000'::uuid AND proposal_id <> '00000000-0000-0000-0000-000000000000'::uuid AND request_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND revision_id <> '00000000-0000-0000-0000-000000000000'::uuid AND seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid AND benefit_id <> '00000000-0000-0000-0000-000000000000'::uuid AND reference_offer_id <> '00000000-0000-0000-0000-000000000000'::uuid AND plan_id <> '00000000-0000-0000-0000-000000000000'::uuid AND price_id <> '00000000-0000-0000-0000-000000000000'::uuid AND approved_by_actor_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                CONSTRAINT ck_gift_replacement_agreements_authority CHECK (authority IN ('marketplace','supplier')),
                CONSTRAINT ck_gift_replacement_agreements_market CHECK (char_length(market) BETWEEN 1 AND 16 AND market = btrim(market)),
                CONSTRAINT ck_gift_replacement_agreements_currency CHECK (currency ~ '^[A-Z]{3}$'),
                CONSTRAINT ck_gift_replacement_agreements_scale CHECK (currency_decimal_places BETWEEN 0 AND 4 AND sales_channel BETWEEN 0 AND 5),
                CONSTRAINT ck_gift_replacement_agreements_amounts CHECK (quantity > 0 AND unit_price_minor > 0 AND total_minor > 0 AND customer_charge_minor = 0),
                CONSTRAINT ck_gift_replacement_agreements_fingerprints CHECK (terms_fingerprint ~ '^[0-9a-f]{64}$' AND original_terms_fingerprint ~ '^[0-9a-f]{64}$' AND proposed_terms_fingerprint ~ '^[0-9a-f]{64}$'),
                CONSTRAINT fk_gift_replacement_agreements_proposal FOREIGN KEY (proposal_id) REFERENCES promotion.campaign_gift_replacement_proposals (proposal_id) ON DELETE RESTRICT,
                CONSTRAINT fk_gift_replacement_agreements_request FOREIGN KEY (request_id) REFERENCES promotion.campaign_participation_requests (request_id) ON DELETE CASCADE,
                CONSTRAINT fk_gift_replacement_agreements_revision FOREIGN KEY (revision_id) REFERENCES promotion.campaign_contract_revisions (revision_id) ON DELETE CASCADE,
                CONSTRAINT fk_gift_replacement_agreements_benefit FOREIGN KEY (benefit_id) REFERENCES promotion.campaign_benefits (benefit_id) ON DELETE CASCADE,
                CONSTRAINT fk_gift_replacement_agreements_gift_item FOREIGN KEY (gift_item_id) REFERENCES promotion.campaign_benefit_gift_items (gift_item_id) ON DELETE CASCADE,
                CONSTRAINT fk_gift_replacement_agreements_tier_gift FOREIGN KEY (tier_gift_id) REFERENCES promotion.campaign_benefit_tier_gifts (tier_gift_id) ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX ux_gift_replacement_agreements_proposal ON promotion.campaign_gift_replacement_agreements (proposal_id);
            CREATE UNIQUE INDEX ux_gift_replacement_agreements_request ON promotion.campaign_gift_replacement_agreements (request_id);
            CREATE UNIQUE INDEX ux_gift_replacement_agreements_gift_item ON promotion.campaign_gift_replacement_agreements (gift_item_id) WHERE gift_item_id IS NOT NULL;
            CREATE UNIQUE INDEX ux_gift_replacement_agreements_tier_gift ON promotion.campaign_gift_replacement_agreements (tier_gift_id) WHERE tier_gift_id IS NOT NULL;
            CREATE INDEX ix_gift_replacement_agreements_revision ON promotion.campaign_gift_replacement_agreements (revision_id);
            CREATE INDEX ix_campaign_gift_replacement_agreements_benefit_id ON promotion.campaign_gift_replacement_agreements (benefit_id);

            CREATE TABLE promotion.campaign_gift_replacement_shares (
                share_id uuid NOT NULL,
                agreement_id uuid NOT NULL,
                revision_id uuid NOT NULL,
                allocation_id uuid NOT NULL,
                allocation_order integer NOT NULL,
                party_type character varying(16) NOT NULL,
                party_id uuid NULL,
                share_bps integer NOT NULL,
                share_amount_minor bigint NOT NULL,
                CONSTRAINT pk_campaign_gift_replacement_shares PRIMARY KEY (share_id),
                CONSTRAINT ck_gift_replacement_shares_order CHECK (allocation_order >= 0),
                CONSTRAINT ck_gift_replacement_shares_type CHECK (party_type IN ('platform','seller','partner')),
                CONSTRAINT ck_gift_replacement_shares_party CHECK (party_id IS NULL OR party_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                CONSTRAINT ck_gift_replacement_shares_bps CHECK (share_bps BETWEEN 0 AND 10000),
                CONSTRAINT ck_gift_replacement_shares_amount CHECK (share_amount_minor >= 0),
                CONSTRAINT fk_gift_replacement_shares_agreement FOREIGN KEY (agreement_id) REFERENCES promotion.campaign_gift_replacement_agreements (agreement_id) ON DELETE CASCADE,
                CONSTRAINT fk_gift_replacement_shares_revision FOREIGN KEY (revision_id) REFERENCES promotion.campaign_contract_revisions (revision_id) ON DELETE CASCADE,
                CONSTRAINT fk_gift_replacement_shares_allocation FOREIGN KEY (allocation_id) REFERENCES promotion.campaign_funding_allocations (allocation_id) ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX ux_gift_replacement_shares_alloc ON promotion.campaign_gift_replacement_shares (agreement_id, allocation_id);
            CREATE UNIQUE INDEX ux_gift_replacement_shares_order ON promotion.campaign_gift_replacement_shares (agreement_id, allocation_order);
            CREATE INDEX ix_gift_replacement_shares_revision ON promotion.campaign_gift_replacement_shares (revision_id);
            CREATE INDEX ix_campaign_gift_replacement_shares_allocation_id ON promotion.campaign_gift_replacement_shares (allocation_id);

            CREATE OR REPLACE FUNCTION promotion.fn_gift_replacement_proposal_guard() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    IF NEW.status <> 'pending' OR NEW.version <> 1 OR NEW.decided_at IS NOT NULL OR NEW.decided_by_actor_id IS NOT NULL THEN
                        RAISE EXCEPTION 'gift replacement proposal must be inserted pending' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END IF;
                IF TG_OP = 'DELETE' THEN
                    RAISE EXCEPTION 'gift replacement proposals are append-only history' USING ERRCODE = '23514';
                END IF;
                IF OLD.status <> 'pending' THEN
                    RAISE EXCEPTION 'gift replacement proposal % is already decided', OLD.proposal_id USING ERRCODE = '23514';
                END IF;
                IF NEW.status NOT IN ('approved','rejected','withdrawn','invalidated') THEN
                    RAISE EXCEPTION 'gift replacement proposal % transition to % is not allowed', OLD.proposal_id, NEW.status USING ERRCODE = '23514';
                END IF;
                IF NEW.version <> OLD.version + 1 THEN
                    RAISE EXCEPTION 'gift replacement proposal % must increment its version once', OLD.proposal_id USING ERRCODE = '23514';
                END IF;
                IF NEW.proposal_id IS DISTINCT FROM OLD.proposal_id
                   OR NEW.request_id IS DISTINCT FROM OLD.request_id
                   OR NEW.campaign_id IS DISTINCT FROM OLD.campaign_id
                   OR NEW.campaign_revision IS DISTINCT FROM OLD.campaign_revision
                   OR NEW.revision_id IS DISTINCT FROM OLD.revision_id
                   OR NEW.terms_fingerprint IS DISTINCT FROM OLD.terms_fingerprint
                   OR NEW.original_terms_fingerprint IS DISTINCT FROM OLD.original_terms_fingerprint
                   OR NEW.proposed_terms_fingerprint IS DISTINCT FROM OLD.proposed_terms_fingerprint
                   OR NEW.seller_party_id IS DISTINCT FROM OLD.seller_party_id
                   OR NEW.proposal_version IS DISTINCT FROM OLD.proposal_version
                   OR NEW.benefit_id IS DISTINCT FROM OLD.benefit_id
                   OR NEW.tier_id IS DISTINCT FROM OLD.tier_id
                   OR NEW.gift_item_id IS DISTINCT FROM OLD.gift_item_id
                   OR NEW.tier_gift_id IS DISTINCT FROM OLD.tier_gift_id
                   OR NEW.original_row_kind IS DISTINCT FROM OLD.original_row_kind
                   OR NEW.original_reference_offer_id IS DISTINCT FROM OLD.original_reference_offer_id
                   OR NEW.original_bundle_id IS DISTINCT FROM OLD.original_bundle_id
                   OR NEW.original_bundle_revision IS DISTINCT FROM OLD.original_bundle_revision
                   OR NEW.proposed_row_kind IS DISTINCT FROM OLD.proposed_row_kind
                   OR NEW.proposed_reference_offer_id IS DISTINCT FROM OLD.proposed_reference_offer_id
                   OR NEW.proposed_bundle_id IS DISTINCT FROM OLD.proposed_bundle_id
                   OR NEW.proposed_bundle_revision IS DISTINCT FROM OLD.proposed_bundle_revision
                   OR NEW.quantity IS DISTINCT FROM OLD.quantity
                   OR NEW.authority IS DISTINCT FROM OLD.authority
                   OR NEW.plan_id IS DISTINCT FROM OLD.plan_id
                   OR NEW.market IS DISTINCT FROM OLD.market
                   OR NEW.currency IS DISTINCT FROM OLD.currency
                   OR NEW.currency_decimal_places IS DISTINCT FROM OLD.currency_decimal_places
                   OR NEW.sales_channel IS DISTINCT FROM OLD.sales_channel
                   OR NEW.proposed_price_id IS DISTINCT FROM OLD.proposed_price_id
                   OR NEW.proposed_unit_price_minor IS DISTINCT FROM OLD.proposed_unit_price_minor
                   OR NEW.proposed_total_minor IS DISTINCT FROM OLD.proposed_total_minor
                   OR NEW.customer_charge_minor IS DISTINCT FROM OLD.customer_charge_minor
                   OR NEW.original_terms_json IS DISTINCT FROM OLD.original_terms_json
                   OR NEW.proposed_terms_json IS DISTINCT FROM OLD.proposed_terms_json
                   OR NEW.response_deadline IS DISTINCT FROM OLD.response_deadline
                   OR NEW.submitted_by_party_id IS DISTINCT FROM OLD.submitted_by_party_id
                   OR NEW.submitted_at IS DISTINCT FROM OLD.submitted_at THEN
                    RAISE EXCEPTION 'gift replacement proposal % terms are immutable', OLD.proposal_id USING ERRCODE = '23514';
                END IF;
                IF NEW.status = 'approved' AND NEW.decided_by_actor_id IS NULL THEN
                    RAISE EXCEPTION 'gift replacement approval for proposal % requires an actor', OLD.proposal_id USING ERRCODE = '23514';
                END IF;
                IF NEW.decided_at IS NULL THEN
                    RAISE EXCEPTION 'gift replacement decision for proposal % requires a timestamp', OLD.proposal_id USING ERRCODE = '23514';
                END IF;
                RETURN NEW;
            END;
            $$;

            CREATE OR REPLACE FUNCTION promotion.fn_gift_replacement_append_only_guard() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'gift replacement agreements and shares are append-only' USING ERRCODE = '23514';
            END;
            $$;

            CREATE TRIGGER trg_gift_replacement_proposals_guard
                BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_gift_replacement_proposals
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_gift_replacement_proposal_guard();
            CREATE TRIGGER trg_gift_replacement_agreements_append_only
                BEFORE UPDATE OR DELETE ON promotion.campaign_gift_replacement_agreements
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_gift_replacement_append_only_guard();
            CREATE TRIGGER trg_gift_replacement_shares_append_only
                BEFORE UPDATE OR DELETE ON promotion.campaign_gift_replacement_shares
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_gift_replacement_append_only_guard();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM promotion.campaign_gift_replacement_proposals)
                   OR EXISTS (SELECT 1 FROM promotion.campaign_gift_replacement_agreements)
                   OR EXISTS (SELECT 1 FROM promotion.campaign_gift_replacement_shares) THEN
                    RAISE EXCEPTION 'cannot drop seller gift replacement history';
                END IF;
            END $$;

            DROP TRIGGER IF EXISTS trg_gift_replacement_shares_append_only ON promotion.campaign_gift_replacement_shares;
            DROP TRIGGER IF EXISTS trg_gift_replacement_agreements_append_only ON promotion.campaign_gift_replacement_agreements;
            DROP TRIGGER IF EXISTS trg_gift_replacement_proposals_guard ON promotion.campaign_gift_replacement_proposals;
            DROP FUNCTION IF EXISTS promotion.fn_gift_replacement_append_only_guard();
            DROP FUNCTION IF EXISTS promotion.fn_gift_replacement_proposal_guard();
            DROP TABLE promotion.campaign_gift_replacement_shares;
            DROP TABLE promotion.campaign_gift_replacement_agreements;
            DROP TABLE promotion.campaign_gift_replacement_proposals;

            CREATE OR REPLACE FUNCTION promotion.fn_contract_revision_guard() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    IF NEW.lifecycle <> 'draft' THEN
                        RAISE EXCEPTION 'campaign contract revision must be created as draft';
                    END IF;
                    RETURN NEW;
                END IF;
                IF TG_OP = 'DELETE' THEN
                    IF OLD.lifecycle <> 'draft' THEN
                        RAISE EXCEPTION 'campaign contract revision % is immutable after draft', OLD.revision_id USING ERRCODE = '23514';
                    END IF;
                    RETURN OLD;
                END IF;
                IF OLD.lifecycle <> 'draft' THEN
                    IF NEW.campaign_id IS DISTINCT FROM OLD.campaign_id
                       OR NEW.revision_number IS DISTINCT FROM OLD.revision_number
                       OR NEW.contract_version IS DISTINCT FROM OLD.contract_version
                       OR NEW.name IS DISTINCT FROM OLD.name
                       OR NEW.seller_party_id IS DISTINCT FROM OLD.seller_party_id
                       OR NEW.market IS DISTINCT FROM OLD.market
                       OR NEW.currency IS DISTINCT FROM OLD.currency
                       OR NEW.effective_from IS DISTINCT FROM OLD.effective_from
                       OR NEW.effective_to IS DISTINCT FROM OLD.effective_to
                       OR NEW.participation_deadline IS DISTINCT FROM OLD.participation_deadline
                       OR NEW.terms_fingerprint IS DISTINCT FROM OLD.terms_fingerprint
                       OR NEW.localized_names_json IS DISTINCT FROM OLD.localized_names_json
                       OR NEW.description IS DISTINCT FROM OLD.description
                       OR NEW.combinable_with_campaigns IS DISTINCT FROM OLD.combinable_with_campaigns THEN
                        RAISE EXCEPTION 'campaign contract revision % material terms are immutable after draft', OLD.revision_id USING ERRCODE = '23514';
                    END IF;
                END IF;
                IF OLD.lifecycle IS DISTINCT FROM NEW.lifecycle THEN
                    IF NOT (
                        (OLD.lifecycle = 'draft' AND NEW.lifecycle IN ('confirmed','withdrawn'))
                        OR (OLD.lifecycle = 'confirmed' AND NEW.lifecycle IN ('published','superseded','withdrawn'))
                        OR (OLD.lifecycle = 'published' AND NEW.lifecycle IN ('active','expired','withdrawn','superseded'))
                        OR (OLD.lifecycle = 'active' AND NEW.lifecycle IN ('expired','withdrawn','superseded'))
                    ) THEN
                        RAISE EXCEPTION 'campaign contract revision % lifecycle transition % -> % is not allowed', OLD.revision_id, OLD.lifecycle, NEW.lifecycle USING ERRCODE = '23514';
                    END IF;
                END IF;
                RETURN NEW;
            END;
            $$;

            ALTER TABLE promotion.campaign_contract_revisions
                DROP COLUMN allow_seller_gift_replacement;
            """);
    }
}
