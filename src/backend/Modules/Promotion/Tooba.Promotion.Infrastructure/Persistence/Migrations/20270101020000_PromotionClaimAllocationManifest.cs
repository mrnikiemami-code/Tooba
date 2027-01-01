using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Capture the independent, immutable H1 row-set proof only during the original positive reserve.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20270101020000_PromotionClaimAllocationManifest")]
public sealed class PromotionClaimAllocationManifest : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE promotion.promotion_claim_allocation_manifests (
            claim_id uuid NOT NULL,
            campaign_id uuid NOT NULL,
            trusted_namespace text NOT NULL,
            principal_scope text NOT NULL,
            reserve_operation_id uuid NOT NULL,
            reserved_event_id uuid NOT NULL,
            schema_version integer NOT NULL,
            row_count integer NOT NULL,
            fingerprint text NOT NULL,
            created_at timestamp with time zone NOT NULL,
            CONSTRAINT pk_promotion_claim_allocation_manifests PRIMARY KEY (claim_id),
            CONSTRAINT ck_pcam_identity CHECK (trusted_namespace ~ '^[0-9a-f]{64}$' AND principal_scope ~ '^[0-9a-f]{64}$' AND claim_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND reserve_operation_id <> '00000000-0000-0000-0000-000000000000'::uuid AND reserved_event_id <> '00000000-0000-0000-0000-000000000000'::uuid),
            CONSTRAINT ck_pcam_manifest CHECK (schema_version = 1 AND row_count > 0 AND fingerprint ~ '^[0-9a-f]{64}$'),
            CONSTRAINT fk_pcam_member FOREIGN KEY (claim_id, campaign_id)
                REFERENCES promotion.promotion_claim_campaigns (claim_id, campaign_id) ON DELETE RESTRICT,
            CONSTRAINT fk_pcam_receipt FOREIGN KEY (trusted_namespace, principal_scope, reserve_operation_id)
                REFERENCES promotion.promotion_operation_receipts (trusted_namespace, principal_scope, operation_id) ON DELETE RESTRICT
        );
        CREATE INDEX ix_pcam_member ON promotion.promotion_claim_allocation_manifests (claim_id, campaign_id);
        CREATE UNIQUE INDEX ux_pcam_receipt ON promotion.promotion_claim_allocation_manifests (trusted_namespace, principal_scope, reserve_operation_id);
        CREATE UNIQUE INDEX ux_pcam_event ON promotion.promotion_claim_allocation_manifests (reserved_event_id);

        -- No historic backfill: a finalized legacy receipt cannot acquire new evidence.
        CREATE FUNCTION promotion.fn_pcam_insert_original() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NOT EXISTS (
                SELECT 1 FROM promotion.promotion_claims c
                JOIN promotion.promotion_claim_campaigns m ON m.claim_id = c.claim_id
                JOIN promotion.promotion_operation_receipts r
                  ON r.trusted_namespace = NEW.trusted_namespace AND r.principal_scope = NEW.principal_scope
                 AND r.operation_id = NEW.reserve_operation_id
                WHERE c.claim_id = NEW.claim_id AND m.campaign_id = NEW.campaign_id
                  AND c.scope_fingerprint = NEW.trusted_namespace AND c.status = 'reserved' AND c.version = 1
                  AND c.created_at = NEW.created_at AND m.order_id IS NULL
                  AND r.kind = 'reserve' AND r.result_code = 'pending'
                  AND r.receipt_schema = 1 AND r.committed_at <= c.created_at
                  AND clock_timestamp() < c.expires_at AND NOT pg_is_in_recovery()
                  AND NOT EXISTS (SELECT 1 FROM promotion.promotion_claim_campaigns other
                      WHERE other.claim_id = c.claim_id AND other.campaign_id <> m.campaign_id)
            ) OR NOT EXISTS (
                SELECT 1 FROM (
                    SELECT count(*) AS n, min(ordinal) AS first_ordinal, max(ordinal) AS last_ordinal,
                           bool_and(campaign_id = NEW.campaign_id) AS same_campaign
                    FROM (SELECT campaign_id, ordinal FROM promotion.promotion_claim_allocations
                          WHERE claim_id = NEW.claim_id LIMIT (NEW.row_count::bigint + 1)) bounded
                ) shape WHERE shape.n = NEW.row_count AND shape.first_ordinal = 0
                  AND shape.last_ordinal = NEW.row_count - 1 AND shape.same_campaign
            )
            THEN RAISE EXCEPTION 'H1 requires an original pending reserve and complete row set' USING ERRCODE = '23514';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER trg_pcam_insert_original BEFORE INSERT ON promotion.promotion_claim_allocation_manifests
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_pcam_insert_original();
        CREATE TRIGGER trg_pcam_immutable BEFORE UPDATE OR DELETE ON promotion.promotion_claim_allocation_manifests
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE TRIGGER trg_pcam_no_truncate BEFORE TRUNCATE ON promotion.promotion_claim_allocation_manifests
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();

        -- Two-way deferred invariant; a new positive receipt and its proof are one
        -- atomic commitment. Rejected receipts and untouched historic v1 rows are unchanged.
        CREATE FUNCTION promotion.fn_pcam_require_final_receipt() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NOT EXISTS (
                SELECT 1 FROM promotion.promotion_operation_receipts r
                JOIN promotion.promotion_claims c ON c.claim_id = r.claim_id
                WHERE r.trusted_namespace = NEW.trusted_namespace AND r.principal_scope = NEW.principal_scope
                  AND r.operation_id = NEW.reserve_operation_id AND r.claim_id = NEW.claim_id
                  AND r.kind = 'reserve' AND r.result_code = 'reserved' AND r.result_version = 1 AND r.receipt_schema = 1
                  AND r.committed_at >= NEW.created_at AND r.committed_at < c.expires_at
                  AND octet_length(r.result_payload) BETWEEN 1 AND 4096
                  AND r.result_payload::jsonb ->> 'eventId' = NEW.reserved_event_id::text
                  AND r.result_payload::jsonb ->> 'operationId' = NEW.reserve_operation_id::text
                  AND r.result_payload::jsonb ->> 'claimId' = NEW.claim_id::text
            )
            THEN RAISE EXCEPTION 'H1 requires its finalized original reserve receipt' USING ERRCODE = '23514';
            END IF;
            RETURN NULL;
        END $$;
        CREATE CONSTRAINT TRIGGER trg_pcam_final_receipt AFTER INSERT ON promotion.promotion_claim_allocation_manifests
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION promotion.fn_pcam_require_final_receipt();

        CREATE FUNCTION promotion.fn_pcam_require_manifest() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NOT EXISTS (
                SELECT 1 FROM promotion.promotion_claim_allocation_manifests m
                WHERE m.claim_id = NEW.claim_id AND m.trusted_namespace = NEW.trusted_namespace
                  AND m.principal_scope = NEW.principal_scope AND m.reserve_operation_id = NEW.operation_id
            )
            THEN RAISE EXCEPTION 'New positive reserve must include original H1 proof' USING ERRCODE = '23514';
            END IF;
            RETURN NULL;
        END $$;
        CREATE CONSTRAINT TRIGGER trg_pcam_positive_receipt AFTER INSERT OR UPDATE ON promotion.promotion_operation_receipts
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
            WHEN (NEW.kind = 'reserve' AND NEW.result_code = 'reserved')
            EXECUTE FUNCTION promotion.fn_pcam_require_manifest();

        -- Existing allocations are update/delete immutable. Seal the original row set
        -- against later inserts as well, without a per-row database round trip.
        CREATE FUNCTION promotion.fn_pcam_seal_allocations() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF EXISTS (
                SELECT 1 FROM new_rows a JOIN promotion.promotion_claim_allocation_manifests m ON m.claim_id = a.claim_id
            )
            THEN RAISE EXCEPTION 'Original H1 allocation set is sealed' USING ERRCODE = '23514';
            END IF;
            RETURN NULL;
        END $$;
        CREATE TRIGGER trg_pcam_seal_allocations AFTER INSERT ON promotion.promotion_claim_allocations
            REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_pcam_seal_allocations();
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE promotion.promotion_operation_receipts, promotion.promotion_claim_allocations,
            promotion.promotion_claim_allocation_manifests IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.promotion_claim_allocation_manifests)
            THEN RAISE EXCEPTION 'Cannot downgrade with original H1 evidence' USING ERRCODE = '23514';
            END IF;
        END $$;
        DROP TRIGGER trg_pcam_positive_receipt ON promotion.promotion_operation_receipts;
        DROP TRIGGER trg_pcam_seal_allocations ON promotion.promotion_claim_allocations;
        DROP TABLE promotion.promotion_claim_allocation_manifests;
        DROP FUNCTION promotion.fn_pcam_require_manifest();
        DROP FUNCTION promotion.fn_pcam_seal_allocations();
        DROP FUNCTION promotion.fn_pcam_require_final_receipt();
        DROP FUNCTION promotion.fn_pcam_insert_original();
        """);
}
