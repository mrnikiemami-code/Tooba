using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>M1: additive economic publication and claim ledger; no activation, historical backfill or balance seed.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261229120000_PromotionEconomicLedger")]
public sealed class PromotionEconomicLedger : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            CREATE TABLE promotion.promotion_generation (
                id integer NOT NULL,
                version bigint NOT NULL,
                last_mutation_xid text NULL,
                CONSTRAINT pk_promotion_generation PRIMARY KEY (id),
                CONSTRAINT ck_pgen_one CHECK (id = 1 AND version > 0)
            );
            
            
            CREATE TABLE promotion.campaign_capacity_definitions (
                campaign_id uuid NOT NULL,
                currency text NOT NULL,
                currency_scale integer NOT NULL,
                customer_period text NULL,
                calendar integer NOT NULL,
                zone_id text NULL,
                zone_rules_version text NULL,
                week_start integer NULL,
                campaign_start timestamp with time zone NULL,
                definition_version bigint NOT NULL,
                proof_reference text NOT NULL,
                definition_hash text NOT NULL,
                created_at timestamp with time zone NOT NULL,
                CONSTRAINT pk_campaign_capacity_definitions PRIMARY KEY (campaign_id),
                CONSTRAINT ck_pcdef_currency CHECK (currency ~ '^[A-Z]{3}$' AND currency_scale BETWEEN 0 AND 4),
                CONSTRAINT ck_pcdef_version CHECK (definition_version > 0 AND char_length(proof_reference) > 0 AND definition_hash ~ '^[0-9a-f]{64}$'),
                CONSTRAINT ck_pcdef_calendar CHECK (((customer_period IS NULL OR customer_period = 'campaign') AND calendar = 0 AND zone_id IS NULL AND zone_rules_version IS NULL AND week_start IS NULL AND ((customer_period IS NULL AND campaign_start IS NULL) OR (customer_period IS NOT NULL AND customer_period = 'campaign' AND campaign_start IS NOT NULL))) OR (customer_period IS NOT NULL AND customer_period IN ('day','week','month') AND calendar IN (1,2) AND zone_id IS NOT NULL AND char_length(zone_id)>0 AND zone_rules_version IS NOT NULL AND char_length(zone_rules_version)>0 AND campaign_start IS NULL AND ((customer_period = 'week' AND week_start BETWEEN 0 AND 6 AND week_start IS NOT NULL) OR (customer_period <> 'week' AND week_start IS NULL)))),
                CONSTRAINT fk_pcdef_campaign FOREIGN KEY (campaign_id) REFERENCES promotion.commercial_campaigns (campaign_id) ON DELETE RESTRICT
            );
            
            
            CREATE TABLE promotion.campaign_publications (
                revision_id uuid NOT NULL,
                campaign_id uuid NOT NULL,
                publication_version bigint NOT NULL,
                published_commercial_revision bigint NOT NULL,
                promotion_id uuid NOT NULL,
                promotion_version_id uuid NOT NULL,
                rule_version integer NOT NULL,
                terms_fingerprint text NOT NULL,
                payload_hash text NOT NULL,
                scope_fingerprint text NOT NULL,
                policy_version bigint NOT NULL,
                policy_fingerprint text NOT NULL,
                capacity_definition_hash text NOT NULL,
                admission_evidence_hash text NOT NULL,
                combinable boolean NOT NULL,
                currency text NOT NULL,
                currency_scale integer NOT NULL,
                actor_id uuid NOT NULL,
                published_at timestamp with time zone NOT NULL,
                CONSTRAINT pk_campaign_publications PRIMARY KEY (revision_id),
                CONSTRAINT ak_cpub_campaign_revision UNIQUE (campaign_id, revision_id),
                CONSTRAINT ck_cpub_versions CHECK (publication_version > 0 AND published_commercial_revision > 0 AND rule_version > 0 AND policy_version > 0),
                CONSTRAINT ck_cpub_hashes CHECK (terms_fingerprint ~ '^[0-9a-f]{64}$' AND payload_hash ~ '^[0-9a-f]{64}$' AND scope_fingerprint ~ '^[0-9a-f]{64}$' AND policy_fingerprint ~ '^[0-9a-f]{64}$' AND capacity_definition_hash ~ '^[0-9a-f]{64}$' AND admission_evidence_hash ~ '^[0-9a-f]{64}$'),
                CONSTRAINT ck_cpub_currency CHECK (currency ~ '^[A-Z]{3}$' AND currency_scale BETWEEN 0 AND 4),
                CONSTRAINT ck_cpub_ids CHECK (revision_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND promotion_id <> '00000000-0000-0000-0000-000000000000'::uuid AND promotion_version_id <> '00000000-0000-0000-0000-000000000000'::uuid AND actor_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                CONSTRAINT fk_cpub_revision FOREIGN KEY (revision_id) REFERENCES promotion.campaign_contract_revisions (revision_id) ON DELETE RESTRICT,
                CONSTRAINT fk_cpub_campaign FOREIGN KEY (campaign_id) REFERENCES promotion.commercial_campaigns (campaign_id) ON DELETE RESTRICT,
                CONSTRAINT fk_cpub_definition FOREIGN KEY (campaign_id) REFERENCES promotion.campaign_capacity_definitions (campaign_id) ON DELETE RESTRICT
            );
            
            
            CREATE TABLE promotion.campaign_execution_state (
                campaign_id uuid NOT NULL,
                current_revision_id uuid NULL,
                admission_open boolean NOT NULL,
                admission_evidence_hash text NULL,
                admission_valid_until timestamp with time zone NULL,
                epoch bigint NOT NULL,
                commercial_revision bigint NOT NULL,
                updated_at timestamp with time zone NOT NULL,
                CONSTRAINT pk_campaign_execution_state PRIMARY KEY (campaign_id),
                CONSTRAINT ck_cstate_version CHECK (epoch > 0 AND commercial_revision > 0),
                CONSTRAINT ck_cstate_open CHECK ((NOT admission_open AND admission_evidence_hash IS NULL AND admission_valid_until IS NULL) OR (admission_open AND current_revision_id IS NOT NULL AND admission_evidence_hash IS NOT NULL AND admission_evidence_hash ~ '^[0-9a-f]{64}$' AND admission_valid_until IS NOT NULL AND admission_valid_until > updated_at)),
                CONSTRAINT fk_cstate_campaign FOREIGN KEY (campaign_id) REFERENCES promotion.commercial_campaigns (campaign_id) ON DELETE RESTRICT,
                CONSTRAINT fk_cstate_publication FOREIGN KEY (campaign_id, current_revision_id) REFERENCES promotion.campaign_publications (campaign_id, revision_id) ON DELETE RESTRICT
            );
            CREATE INDEX ix_cstate_publication ON promotion.campaign_execution_state (campaign_id, current_revision_id);
            CREATE INDEX ix_cstate_open ON promotion.campaign_execution_state (admission_open, campaign_id) WHERE admission_open;
            
            CREATE TABLE promotion.promotion_claims (
                claim_id uuid NOT NULL,
                scope_fingerprint text NOT NULL,
                actor_user_id uuid NULL,
                customer_id uuid NULL,
                guest_binding uuid NULL,
                cart_id uuid NOT NULL,
                cart_version integer NOT NULL,
                checkout_id uuid NOT NULL,
                order_intent_id uuid NOT NULL,
                plan_id text NOT NULL,
                accepted_fingerprint text NOT NULL,
                policy_version bigint NOT NULL,
                policy_fingerprint text NOT NULL,
                generation bigint NOT NULL,
                currency text NOT NULL,
                currency_scale integer NOT NULL,
                status text NOT NULL,
                version bigint NOT NULL,
                accepted_from timestamp with time zone NOT NULL,
                created_at timestamp with time zone NOT NULL,
                expires_at timestamp with time zone NOT NULL,
                consumed_order_id uuid NULL,
                terminal_at timestamp with time zone NULL,
                terminal_reason text NULL,
                CONSTRAINT pk_promotion_claims PRIMARY KEY (claim_id),
                CONSTRAINT ck_pclaim_identity CHECK (scope_fingerprint ~ '^[0-9a-f]{64}$' AND plan_id ~ '^[0-9a-f]{64}$' AND accepted_fingerprint ~ '^[0-9a-f]{64}$' AND policy_fingerprint ~ '^[0-9a-f]{64}$' AND cart_version > 0 AND policy_version > 0 AND generation > 0 AND (claim_id <> '00000000-0000-0000-0000-000000000000'::uuid AND cart_id <> '00000000-0000-0000-0000-000000000000'::uuid AND checkout_id <> '00000000-0000-0000-0000-000000000000'::uuid AND order_intent_id <> '00000000-0000-0000-0000-000000000000'::uuid)),
                CONSTRAINT ck_pclaim_subject CHECK ((actor_user_id IS NULL) <> (guest_binding IS NULL) AND (actor_user_id IS NULL OR actor_user_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (guest_binding IS NULL OR guest_binding <> '00000000-0000-0000-0000-000000000000'::uuid) AND (customer_id IS NULL OR customer_id <> '00000000-0000-0000-0000-000000000000'::uuid)),
                CONSTRAINT ck_pclaim_currency CHECK (currency ~ '^[A-Z]{3}$' AND currency_scale BETWEEN 0 AND 4),
                CONSTRAINT ck_pclaim_time CHECK (accepted_from <= created_at AND created_at < expires_at AND (terminal_at IS NULL OR terminal_at >= created_at)),
                CONSTRAINT ck_pclaim_state CHECK ((status = 'reserved' AND version = 1 AND consumed_order_id IS NULL AND terminal_at IS NULL AND terminal_reason IS NULL) OR (status = 'consumed' AND version = 2 AND consumed_order_id IS NOT NULL AND consumed_order_id <> '00000000-0000-0000-0000-000000000000'::uuid AND terminal_at IS NOT NULL AND terminal_at < expires_at AND terminal_reason IS NULL) OR (status IN ('released','expired') AND version = 2 AND consumed_order_id IS NULL AND terminal_at IS NOT NULL AND terminal_reason IS NOT NULL AND char_length(terminal_reason)>0 AND (status <> 'expired' OR terminal_at >= expires_at)))
            );
            CREATE UNIQUE INDEX ux_pclaim_checkout ON promotion.promotion_claims (checkout_id) WHERE status IN ('reserved','consumed');
            CREATE UNIQUE INDEX ux_pclaim_intent ON promotion.promotion_claims (order_intent_id) WHERE status IN ('reserved','consumed');
            CREATE UNIQUE INDEX ux_pclaim_order ON promotion.promotion_claims (consumed_order_id) WHERE consumed_order_id IS NOT NULL;
            CREATE INDEX ix_pclaim_expiry ON promotion.promotion_claims (expires_at, claim_id) WHERE status = 'reserved';
            
            CREATE TABLE promotion.promotion_claim_campaigns (
                claim_id uuid NOT NULL,
                campaign_id uuid NOT NULL,
                revision_id uuid NOT NULL,
                commercial_revision bigint NOT NULL,
                publication_version bigint NOT NULL,
                epoch bigint NOT NULL,
                terms_fingerprint text NOT NULL,
                payload_hash text NOT NULL,
                policy_version bigint NOT NULL,
                policy_fingerprint text NOT NULL,
                evidence_hash text NOT NULL,
                window_from timestamp with time zone NOT NULL,
                window_until timestamp with time zone NULL,
                order_id uuid NULL,
                CONSTRAINT pk_promotion_claim_campaigns PRIMARY KEY (claim_id, campaign_id),
                CONSTRAINT ck_pcc_version CHECK (commercial_revision > 0 AND publication_version > 0 AND epoch > 0 AND policy_version > 0),
                CONSTRAINT ck_pcc_hashes CHECK (terms_fingerprint ~ '^[0-9a-f]{64}$' AND payload_hash ~ '^[0-9a-f]{64}$' AND policy_fingerprint ~ '^[0-9a-f]{64}$' AND evidence_hash ~ '^[0-9a-f]{64}$'),
                CONSTRAINT ck_pcc_window CHECK (window_until IS NULL OR window_until > window_from),
                CONSTRAINT ck_pcc_order CHECK (order_id IS NULL OR order_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                CONSTRAINT fk_pcc_claim FOREIGN KEY (claim_id) REFERENCES promotion.promotion_claims (claim_id) ON DELETE RESTRICT,
                CONSTRAINT fk_pcc_publication FOREIGN KEY (campaign_id, revision_id) REFERENCES promotion.campaign_publications (campaign_id, revision_id) ON DELETE RESTRICT
            );
            CREATE INDEX ix_pcc_publication ON promotion.promotion_claim_campaigns (campaign_id, revision_id);
            CREATE UNIQUE INDEX ux_pcc_order ON promotion.promotion_claim_campaigns (campaign_id, order_id) WHERE order_id IS NOT NULL;
            
            CREATE TABLE promotion.promotion_claim_allocations (
                claim_id uuid NOT NULL,
                campaign_id uuid NOT NULL,
                ordinal integer NOT NULL,
                row_kind text NOT NULL,
                parent_ordinal integer NULL,
                benefit_id uuid NOT NULL,
                component_id uuid NULL,
                line_id uuid NULL,
                shipment_group_id uuid NULL,
                commitment_id uuid NULL,
                dimension integer NOT NULL,
                amount_minor bigint NULL,
                quantity_scaled bigint NULL,
                quantity_scale integer NULL,
                original_minor bigint NULL,
                remaining_minor bigint NULL,
                funder_role text NULL,
                provider_id uuid NULL,
                funding_allocation_id uuid NULL,
                residual_minor bigint NULL,
                snapshot_version integer NOT NULL,
                snapshot text NOT NULL,
                snapshot_hash text NOT NULL,
                CONSTRAINT pk_promotion_claim_allocations PRIMARY KEY (claim_id, campaign_id, ordinal),
                CONSTRAINT ck_pca_shape CHECK (ordinal >= 0 AND dimension > 0 AND benefit_id <> '00000000-0000-0000-0000-000000000000'::uuid AND ((row_kind = 'award' AND parent_ordinal IS NULL AND funder_role IS NULL AND provider_id IS NULL AND funding_allocation_id IS NULL AND residual_minor IS NULL) OR (row_kind = 'share' AND parent_ordinal IS NOT NULL AND parent_ordinal >= 0 AND parent_ordinal < ordinal AND amount_minor IS NOT NULL AND quantity_scaled IS NULL AND original_minor IS NULL AND remaining_minor IS NULL AND funder_role IS NOT NULL AND ((funder_role = 'platform' AND provider_id IS NULL) OR (funder_role IN ('seller','partner') AND provider_id IS NOT NULL)) AND funding_allocation_id IS NOT NULL))),
                CONSTRAINT ck_pca_amount CHECK ((amount_minor IS NULL OR amount_minor >= 0) AND ((quantity_scaled IS NULL AND quantity_scale IS NULL) OR (quantity_scaled IS NOT NULL AND quantity_scaled > 0 AND quantity_scale IS NOT NULL AND quantity_scale BETWEEN 0 AND 9)) AND ((original_minor IS NULL AND remaining_minor IS NULL) OR (original_minor IS NOT NULL AND remaining_minor IS NOT NULL AND original_minor >= remaining_minor AND remaining_minor >= 0)) AND (residual_minor IS NULL OR residual_minor >= 0) AND (amount_minor IS NOT NULL OR quantity_scaled IS NOT NULL)),
                CONSTRAINT ck_pca_snapshot CHECK (snapshot_version > 0 AND char_length(snapshot) > 0 AND snapshot_hash ~ '^[0-9a-f]{64}$'),
                CONSTRAINT fk_pca_campaign FOREIGN KEY (claim_id, campaign_id) REFERENCES promotion.promotion_claim_campaigns (claim_id, campaign_id) ON DELETE RESTRICT,
                CONSTRAINT fk_pca_parent FOREIGN KEY (claim_id, campaign_id, parent_ordinal) REFERENCES promotion.promotion_claim_allocations (claim_id, campaign_id, ordinal) ON DELETE RESTRICT
            );
            CREATE INDEX ix_pca_parent ON promotion.promotion_claim_allocations (claim_id, campaign_id, parent_ordinal);
            
            CREATE TABLE promotion.promotion_capacity (
                campaign_id uuid NOT NULL,
                bucket_key text COLLATE "C" NOT NULL,
                kind integer NOT NULL,
                scale integer NOT NULL,
                currency text NULL,
                funder_role text NULL,
                provider_id uuid NULL,
                customer_id uuid NULL,
                period text NULL,
                window_start timestamp with time zone NULL,
                window_end timestamp with time zone NULL,
                definition_version bigint NOT NULL,
                limit_mode text NOT NULL,
                effective_limit_units bigint NULL,
                reserved numeric(38,0) NOT NULL,
                consumed numeric(38,0) NOT NULL,
                version bigint NOT NULL,
                CONSTRAINT pk_promotion_capacity PRIMARY KEY (campaign_id, bucket_key),
                CONSTRAINT ck_pcap_key CHECK (char_length(bucket_key) BETWEEN 1 AND 256 AND bucket_key LIKE 'pc1:%'),
                CONSTRAINT ck_pcap_version CHECK (version > 0 AND definition_version > 0 AND scale BETWEEN 0 AND 4 AND reserved >= 0 AND consumed >= 0),
                CONSTRAINT ck_pcap_limit CHECK ((limit_mode = 'limited' AND effective_limit_units IS NOT NULL AND effective_limit_units >= 0) OR (limit_mode = 'unlimited' AND effective_limit_units IS NULL)),
                CONSTRAINT ck_pcap_shape CHECK ((kind=1 AND currency IS NOT NULL AND currency ~ '^[A-Z]{3}$' AND funder_role IS NULL AND provider_id IS NULL AND customer_id IS NULL AND period IS NULL AND window_start IS NULL AND window_end IS NULL) OR (kind=2 AND scale=0 AND currency IS NULL AND funder_role IS NULL AND provider_id IS NULL AND customer_id IS NULL AND period IS NULL AND window_start IS NULL AND window_end IS NULL) OR (kind=3 AND scale=0 AND currency IS NULL AND funder_role IS NULL AND provider_id IS NULL AND customer_id IS NOT NULL AND customer_id <> '00000000-0000-0000-0000-000000000000'::uuid AND period IN ('campaign','day','week','month') AND period IS NOT NULL AND window_start IS NOT NULL AND ((window_end IS NOT NULL AND window_end>window_start) OR (window_end IS NULL AND period='campaign'))) OR (kind=4 AND currency IS NOT NULL AND currency ~ '^[A-Z]{3}$' AND funder_role IS NOT NULL AND ((funder_role='platform' AND provider_id IS NULL) OR (funder_role IN ('seller','partner') AND provider_id IS NOT NULL AND provider_id <> '00000000-0000-0000-0000-000000000000'::uuid)) AND customer_id IS NULL AND period IS NULL AND window_start IS NULL AND window_end IS NULL)),
                CONSTRAINT fk_pcap_definition FOREIGN KEY (campaign_id) REFERENCES promotion.campaign_capacity_definitions (campaign_id) ON DELETE RESTRICT
            );
            CREATE INDEX ix_pcap_report ON promotion.promotion_capacity (campaign_id, kind, window_start);
            
            CREATE TABLE promotion.promotion_claim_demands (
                claim_id uuid NOT NULL,
                campaign_id uuid NOT NULL,
                bucket_key text COLLATE "C" NOT NULL,
                scale integer NOT NULL,
                units bigint NOT NULL,
                definition_version bigint NOT NULL,
                CONSTRAINT pk_promotion_claim_demands PRIMARY KEY (claim_id, campaign_id, bucket_key),
                CONSTRAINT ck_pcd_units CHECK (units > 0 AND scale BETWEEN 0 AND 4 AND definition_version > 0),
                CONSTRAINT fk_pcd_member FOREIGN KEY (claim_id, campaign_id) REFERENCES promotion.promotion_claim_campaigns (claim_id, campaign_id) ON DELETE RESTRICT,
                CONSTRAINT fk_pcd_bucket FOREIGN KEY (campaign_id, bucket_key) REFERENCES promotion.promotion_capacity (campaign_id, bucket_key) ON DELETE RESTRICT
            );
            CREATE INDEX ix_pcd_bucket ON promotion.promotion_claim_demands (campaign_id, bucket_key);
            
            CREATE TABLE promotion.promotion_capacity_movements (
                claim_id uuid NOT NULL,
                campaign_id uuid NOT NULL,
                bucket_key text COLLATE "C" NOT NULL,
                transition_version bigint NOT NULL,
                operation_id uuid NOT NULL,
                kind text NOT NULL,
                reserved_delta bigint NOT NULL,
                consumed_delta bigint NOT NULL,
                occurred_at timestamp with time zone NOT NULL,
                reason text NULL,
                CONSTRAINT pk_promotion_capacity_movements PRIMARY KEY (claim_id, campaign_id, bucket_key, transition_version),
                CONSTRAINT ck_pcm_kind CHECK (((kind='reserve' AND transition_version=1 AND reserved_delta>0 AND consumed_delta=0) OR (kind='consume' AND transition_version=2 AND reserved_delta<0 AND consumed_delta>0 AND reserved_delta::numeric + consumed_delta::numeric=0) OR (kind IN ('release','expire') AND transition_version=2 AND reserved_delta<0 AND consumed_delta=0)) AND operation_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                CONSTRAINT fk_pcm_demand FOREIGN KEY (claim_id, campaign_id, bucket_key) REFERENCES promotion.promotion_claim_demands (claim_id, campaign_id, bucket_key) ON DELETE RESTRICT
            );
            CREATE INDEX ix_pcm_journal ON promotion.promotion_capacity_movements (campaign_id, bucket_key, occurred_at, claim_id);
            
            CREATE TABLE promotion.promotion_operation_receipts (
                trusted_namespace text NOT NULL,
                principal_scope text NOT NULL,
                operation_id uuid NOT NULL,
                kind text NOT NULL,
                intent_hash text NOT NULL,
                claim_id uuid NULL,
                result_code text NOT NULL,
                result_version bigint NULL,
                receipt_schema integer NOT NULL,
                result_payload text NOT NULL,
                committed_at timestamp with time zone NOT NULL,
                CONSTRAINT pk_promotion_operation_receipts PRIMARY KEY (trusted_namespace, principal_scope, operation_id),
                CONSTRAINT ck_por_identity CHECK (char_length(trusted_namespace) BETWEEN 1 AND 128 AND principal_scope ~ '^[0-9a-f]{64}$' AND intent_hash ~ '^[0-9a-f]{64}$' AND operation_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                CONSTRAINT ck_por_result CHECK (kind IN ('reserve','commit','release','expire') AND char_length(result_code)>0 AND receipt_schema>0 AND char_length(result_payload)>0 AND (result_version IS NULL OR result_version>0)),
                CONSTRAINT fk_por_claim FOREIGN KEY (claim_id) REFERENCES promotion.promotion_claims (claim_id) ON DELETE RESTRICT
            );
            CREATE INDEX ix_por_claim ON promotion.promotion_operation_receipts (claim_id);
            
            INSERT INTO promotion.promotion_generation (id, version) VALUES (1, 1);
            
            CREATE FUNCTION promotion.fn_economic_generation_lock() RETURNS void LANGUAGE plpgsql AS $$
            DECLARE
                xid text := pg_current_xact_id()::text;
            BEGIN
                -- Existing serializable writers may already hold a campaign row. NOWAIT prevents
                -- inversion with future reserve's generation SHARE -> campaign lock order.
                PERFORM version FROM promotion.promotion_generation WHERE id = 1 FOR UPDATE NOWAIT;
                IF NOT FOUND THEN RAISE EXCEPTION 'promotion generation missing' USING ERRCODE = '23514'; END IF;
                UPDATE promotion.promotion_generation SET version = version + 1, last_mutation_xid = xid
                    WHERE id = 1 AND last_mutation_xid IS DISTINCT FROM xid;
            EXCEPTION WHEN lock_not_available THEN
                RAISE EXCEPTION 'promotion generation contention' USING ERRCODE = '40001';
            END;
            $$;
            CREATE FUNCTION promotion.fn_economic_generation_trigger() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                PERFORM promotion.fn_economic_generation_lock();
                RETURN NULL;
            END;
            $$;
            CREATE FUNCTION promotion.fn_economic_invalidate() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                -- Only currently admitted state rows need invalidation. Statement transition
                -- relations make bulk participation/contract updates set based.
                IF TG_OP = 'INSERT' THEN
                    UPDATE promotion.campaign_execution_state s
                        SET admission_open = false, admission_evidence_hash = NULL, admission_valid_until = NULL,
                            epoch = epoch + 1, updated_at = statement_timestamp()
                        FROM (SELECT DISTINCT campaign_id FROM new_rows) d
                        WHERE s.campaign_id = d.campaign_id AND s.admission_open;
                ELSIF TG_OP = 'DELETE' THEN
                    UPDATE promotion.campaign_execution_state s
                        SET admission_open = false, admission_evidence_hash = NULL, admission_valid_until = NULL,
                            epoch = epoch + 1, updated_at = statement_timestamp()
                        FROM (SELECT DISTINCT campaign_id FROM old_rows) d
                        WHERE s.campaign_id = d.campaign_id AND s.admission_open;
                ELSE
                    UPDATE promotion.campaign_execution_state s
                        SET admission_open = false, admission_evidence_hash = NULL, admission_valid_until = NULL,
                            epoch = epoch + 1, updated_at = statement_timestamp()
                        FROM (SELECT campaign_id FROM new_rows UNION SELECT campaign_id FROM old_rows) d
                        WHERE s.campaign_id = d.campaign_id AND s.admission_open;
                END IF;
                RETURN NULL;
            END;
            $$;
            CREATE TRIGGER trg_economic_fence BEFORE INSERT OR UPDATE OR DELETE ON promotion.commercial_campaigns
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_generation_trigger();
            CREATE TRIGGER trg_economic_after_insert AFTER INSERT ON promotion.commercial_campaigns
                REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_after_update AFTER UPDATE ON promotion.commercial_campaigns
                REFERENCING OLD TABLE AS old_rows NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_after_delete AFTER DELETE ON promotion.commercial_campaigns
                REFERENCING OLD TABLE AS old_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_fence BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_contract_revisions
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_generation_trigger();
            CREATE TRIGGER trg_economic_after_insert AFTER INSERT ON promotion.campaign_contract_revisions
                REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_after_update AFTER UPDATE ON promotion.campaign_contract_revisions
                REFERENCING OLD TABLE AS old_rows NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_after_delete AFTER DELETE ON promotion.campaign_contract_revisions
                REFERENCING OLD TABLE AS old_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_fence BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_participation_requests
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_generation_trigger();
            CREATE TRIGGER trg_economic_after_insert AFTER INSERT ON promotion.campaign_participation_requests
                REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_after_update AFTER UPDATE ON promotion.campaign_participation_requests
                REFERENCING OLD TABLE AS old_rows NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_after_delete AFTER DELETE ON promotion.campaign_participation_requests
                REFERENCING OLD TABLE AS old_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_fence BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_gift_replacement_proposals
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_generation_trigger();
            CREATE TRIGGER trg_economic_after_insert AFTER INSERT ON promotion.campaign_gift_replacement_proposals
                REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_after_update AFTER UPDATE ON promotion.campaign_gift_replacement_proposals
                REFERENCING OLD TABLE AS old_rows NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_after_delete AFTER DELETE ON promotion.campaign_gift_replacement_proposals
                REFERENCING OLD TABLE AS old_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_fence BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_gift_replacement_agreements
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_generation_trigger();
            CREATE TRIGGER trg_economic_after_insert AFTER INSERT ON promotion.campaign_gift_replacement_agreements
                REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_after_update AFTER UPDATE ON promotion.campaign_gift_replacement_agreements
                REFERENCING OLD TABLE AS old_rows NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE TRIGGER trg_economic_after_delete AFTER DELETE ON promotion.campaign_gift_replacement_agreements
                REFERENCING OLD TABLE AS old_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_invalidate();
            CREATE FUNCTION promotion.fn_economic_immutable() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'economic history is immutable' USING ERRCODE = '23514';
            END;
            $$;
            CREATE TRIGGER trg_economic_immutable BEFORE UPDATE OR DELETE ON promotion.campaign_capacity_definitions
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_immutable BEFORE UPDATE OR DELETE ON promotion.campaign_publications
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_immutable BEFORE UPDATE OR DELETE ON promotion.promotion_claim_allocations
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_immutable BEFORE UPDATE OR DELETE ON promotion.promotion_claim_demands
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_immutable BEFORE UPDATE OR DELETE ON promotion.promotion_capacity_movements
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_immutable BEFORE UPDATE OR DELETE ON promotion.promotion_operation_receipts
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_generation_no_delete BEFORE DELETE ON promotion.promotion_generation
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_state_no_delete BEFORE DELETE ON promotion.campaign_execution_state
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
            
            CREATE TRIGGER trg_economic_no_truncate BEFORE TRUNCATE ON promotion.promotion_generation
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_no_truncate BEFORE TRUNCATE ON promotion.campaign_capacity_definitions
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_no_truncate BEFORE TRUNCATE ON promotion.campaign_publications
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_no_truncate BEFORE TRUNCATE ON promotion.campaign_execution_state
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_no_truncate BEFORE TRUNCATE ON promotion.promotion_claims
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_no_truncate BEFORE TRUNCATE ON promotion.promotion_claim_campaigns
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_no_truncate BEFORE TRUNCATE ON promotion.promotion_claim_allocations
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_no_truncate BEFORE TRUNCATE ON promotion.promotion_capacity
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_no_truncate BEFORE TRUNCATE ON promotion.promotion_claim_demands
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_no_truncate BEFORE TRUNCATE ON promotion.promotion_capacity_movements
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
            CREATE TRIGGER trg_economic_no_truncate BEFORE TRUNCATE ON promotion.promotion_operation_receipts
                FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();

            CREATE FUNCTION promotion.fn_economic_claim_transition() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'claim deletion forbidden' USING ERRCODE = '23514'; END IF;
                IF OLD.status <> 'reserved' OR OLD.version <> 1 OR NEW.version <> 2 OR NEW.status NOT IN ('consumed','released','expired')
                    OR (to_jsonb(NEW) - ARRAY['status','version','consumed_order_id','terminal_at','terminal_reason'])
                        IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['status','version','consumed_order_id','terminal_at','terminal_reason']) THEN
                    RAISE EXCEPTION 'invalid claim transition' USING ERRCODE = '23514';
                END IF;
                RETURN NEW;
            END;
            $$;
            CREATE TRIGGER trg_economic_claim_transition BEFORE UPDATE OR DELETE ON promotion.promotion_claims
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_claim_transition();
            
            CREATE FUNCTION promotion.fn_economic_membership_transition() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'claim membership deletion forbidden' USING ERRCODE = '23514'; END IF;
                IF OLD.order_id IS NOT NULL OR NEW.order_id IS NULL OR (to_jsonb(NEW) - 'order_id') IS DISTINCT FROM (to_jsonb(OLD) - 'order_id') THEN
                    RAISE EXCEPTION 'invalid claim membership transition' USING ERRCODE = '23514';
                END IF;
                RETURN NEW;
            END;
            $$;
            CREATE TRIGGER trg_economic_membership_transition BEFORE UPDATE OR DELETE ON promotion.promotion_claim_campaigns
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_membership_transition();
            
            CREATE FUNCTION promotion.fn_economic_bucket_transition() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'capacity deletion forbidden' USING ERRCODE = '23514'; END IF;
                IF NEW.version <> OLD.version + 1 OR
                    (to_jsonb(NEW) - ARRAY['reserved','consumed','version','limit_mode','effective_limit_units'])
                    IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['reserved','consumed','version','limit_mode','effective_limit_units']) THEN
                    RAISE EXCEPTION 'invalid capacity transition' USING ERRCODE = '23514';
                END IF;
                RETURN NEW;
            END;
            $$;
            CREATE TRIGGER trg_economic_bucket_transition BEFORE UPDATE OR DELETE ON promotion.promotion_capacity
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_bucket_transition();
            
            CREATE FUNCTION promotion.fn_economic_publication_guard() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM promotion.campaign_contract_revisions r
                    JOIN promotion.commercial_campaigns c ON c.campaign_id = r.campaign_id
                    JOIN promotion.eligibility_headers h ON h.revision_id = r.revision_id
                    JOIN promotion.eligibility_rules e ON e.revision_id = r.revision_id
                    JOIN promotion.campaign_reward_snapshots s ON s.revision_id = r.revision_id
                    JOIN promotion.campaign_capacity_definitions d ON d.campaign_id = r.campaign_id
                    WHERE r.revision_id = NEW.revision_id AND r.campaign_id = NEW.campaign_id
                        AND r.lifecycle IN ('published','active') AND c.revision = NEW.published_commercial_revision
                        AND r.terms_fingerprint = NEW.terms_fingerprint AND h.terms_fingerprint = NEW.terms_fingerprint
                        AND h.rule_count = 1 AND e.promotion_id = NEW.promotion_id AND e.promotion_version_id = NEW.promotion_version_id
                        AND e.version_number = NEW.rule_version AND s.campaign_id = NEW.campaign_id
                        AND s.terms_fingerprint = NEW.terms_fingerprint AND s.payload_hash = NEW.payload_hash
                        AND r.combinable_with_campaigns = NEW.combinable AND r.currency = NEW.currency
                        AND d.definition_hash = NEW.capacity_definition_hash AND d.currency = NEW.currency AND d.currency_scale = NEW.currency_scale
                ) THEN RAISE EXCEPTION 'economic publication material mismatch' USING ERRCODE = '23514'; END IF;
                RETURN NEW;
            END;
            $$;
            CREATE TRIGGER trg_economic_publication_guard BEFORE INSERT ON promotion.campaign_publications
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_publication_guard();
            
            CREATE FUNCTION promotion.fn_economic_state_guard() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'UPDATE' AND NEW.epoch <> OLD.epoch + 1 THEN
                    RAISE EXCEPTION 'invalid economic epoch' USING ERRCODE = '23514';
                END IF;
                IF NEW.admission_open AND NOT EXISTS (
                    SELECT 1 FROM promotion.campaign_publications p
                    JOIN promotion.campaign_contract_revisions r ON r.revision_id=p.revision_id
                    JOIN promotion.commercial_campaigns c ON c.campaign_id=p.campaign_id
                    WHERE p.campaign_id=NEW.campaign_id AND p.revision_id=NEW.current_revision_id
                        AND r.lifecycle='active' AND c.revision=NEW.commercial_revision
                        AND r.effective_from <= NEW.updated_at AND (r.effective_to IS NULL OR r.effective_to >= NEW.admission_valid_until)
                ) THEN RAISE EXCEPTION 'economic state is not current active publication' USING ERRCODE = '23514'; END IF;
                RETURN NEW;
            END;
            $$;
            CREATE TRIGGER trg_economic_state_guard BEFORE INSERT OR UPDATE ON promotion.campaign_execution_state
                FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_state_guard();
            """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM promotion.campaign_capacity_definitions)
                   OR EXISTS (SELECT 1 FROM promotion.campaign_publications)
                   OR EXISTS (SELECT 1 FROM promotion.campaign_execution_state)
                   OR EXISTS (SELECT 1 FROM promotion.promotion_claims)
                   OR EXISTS (SELECT 1 FROM promotion.promotion_claim_campaigns)
                   OR EXISTS (SELECT 1 FROM promotion.promotion_claim_allocations)
                   OR EXISTS (SELECT 1 FROM promotion.promotion_capacity)
                   OR EXISTS (SELECT 1 FROM promotion.promotion_claim_demands)
                   OR EXISTS (SELECT 1 FROM promotion.promotion_capacity_movements)
                   OR EXISTS (SELECT 1 FROM promotion.promotion_operation_receipts) THEN
                    RAISE EXCEPTION 'Cannot downgrade while economic publication or claim evidence exists';
                END IF;
            END;
            $$;
            DROP TRIGGER trg_economic_fence ON promotion.commercial_campaigns;
            DROP TRIGGER trg_economic_after_insert ON promotion.commercial_campaigns;
            DROP TRIGGER trg_economic_after_update ON promotion.commercial_campaigns;
            DROP TRIGGER trg_economic_after_delete ON promotion.commercial_campaigns;
            DROP TRIGGER trg_economic_fence ON promotion.campaign_contract_revisions;
            DROP TRIGGER trg_economic_after_insert ON promotion.campaign_contract_revisions;
            DROP TRIGGER trg_economic_after_update ON promotion.campaign_contract_revisions;
            DROP TRIGGER trg_economic_after_delete ON promotion.campaign_contract_revisions;
            DROP TRIGGER trg_economic_fence ON promotion.campaign_participation_requests;
            DROP TRIGGER trg_economic_after_insert ON promotion.campaign_participation_requests;
            DROP TRIGGER trg_economic_after_update ON promotion.campaign_participation_requests;
            DROP TRIGGER trg_economic_after_delete ON promotion.campaign_participation_requests;
            DROP TRIGGER trg_economic_fence ON promotion.campaign_gift_replacement_proposals;
            DROP TRIGGER trg_economic_after_insert ON promotion.campaign_gift_replacement_proposals;
            DROP TRIGGER trg_economic_after_update ON promotion.campaign_gift_replacement_proposals;
            DROP TRIGGER trg_economic_after_delete ON promotion.campaign_gift_replacement_proposals;
            DROP TRIGGER trg_economic_fence ON promotion.campaign_gift_replacement_agreements;
            DROP TRIGGER trg_economic_after_insert ON promotion.campaign_gift_replacement_agreements;
            DROP TRIGGER trg_economic_after_update ON promotion.campaign_gift_replacement_agreements;
            DROP TRIGGER trg_economic_after_delete ON promotion.campaign_gift_replacement_agreements;
            DROP TABLE promotion.promotion_operation_receipts;
            DROP TABLE promotion.promotion_capacity_movements;
            DROP TABLE promotion.promotion_claim_demands;
            DROP TABLE promotion.promotion_capacity;
            DROP TABLE promotion.promotion_claim_allocations;
            DROP TABLE promotion.promotion_claim_campaigns;
            DROP TABLE promotion.promotion_claims;
            DROP TABLE promotion.campaign_execution_state;
            DROP TABLE promotion.campaign_publications;
            DROP TABLE promotion.campaign_capacity_definitions;
            DROP TABLE promotion.promotion_generation;
            DROP FUNCTION promotion.fn_economic_state_guard();
            DROP FUNCTION promotion.fn_economic_publication_guard();
            DROP FUNCTION promotion.fn_economic_bucket_transition();
            DROP FUNCTION promotion.fn_economic_membership_transition();
            DROP FUNCTION promotion.fn_economic_claim_transition();
            DROP FUNCTION promotion.fn_economic_immutable();
            DROP FUNCTION promotion.fn_economic_invalidate();
            DROP FUNCTION promotion.fn_economic_generation_trigger();
            DROP FUNCTION promotion.fn_economic_generation_lock();
            """);
}
