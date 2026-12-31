using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Append-only owner proof references for each authorized economic-publication epoch.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261229122000_PromotionEconomicAdmissionProofs")]
public sealed class PromotionEconomicAdmissionProofs : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE promotion.campaign_publications, promotion.campaign_execution_state IN ACCESS EXCLUSIVE MODE NOWAIT;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.campaign_execution_state WHERE admission_open)
            THEN RAISE EXCEPTION 'Existing admission requires approved proof reconciliation' USING ERRCODE = '23514';
            END IF;
        END $$;
        CREATE TABLE promotion.campaign_economic_admission_proofs (
            campaign_id uuid NOT NULL,
            epoch bigint NOT NULL,
            revision_id uuid NOT NULL,
            commercial_revision bigint NOT NULL,
            evidence_hash text NOT NULL,
            valid_until timestamptz NOT NULL,
            recorded_at timestamptz NOT NULL,
            proof_payload jsonb NOT NULL,
            CONSTRAINT pk_economic_admission_proofs PRIMARY KEY (campaign_id, epoch),
            CONSTRAINT ck_economic_proof_version CHECK (epoch > 0 AND commercial_revision > 0 AND valid_until > recorded_at),
            CONSTRAINT ck_economic_proof_payload CHECK (evidence_hash ~ '^[0-9a-f]{64}$' AND jsonb_typeof(proof_payload) = 'object'),
            CONSTRAINT fk_economic_proofs_publication FOREIGN KEY (campaign_id, revision_id)
                REFERENCES promotion.campaign_publications (campaign_id, revision_id) ON DELETE RESTRICT
        );
        CREATE INDEX ix_economic_proofs_publication
            ON promotion.campaign_economic_admission_proofs (campaign_id, revision_id);
        CREATE TRIGGER trg_economic_proof_immutable BEFORE UPDATE OR DELETE ON promotion.campaign_economic_admission_proofs
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE TRIGGER trg_economic_proof_no_truncate BEFORE TRUNCATE ON promotion.campaign_economic_admission_proofs
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();

        CREATE FUNCTION promotion.fn_economic_require_admission_proof() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW.admission_open AND NOT EXISTS (
                SELECT 1 FROM promotion.campaign_economic_admission_proofs p
                WHERE p.campaign_id = NEW.campaign_id AND p.epoch = NEW.epoch
                    AND p.revision_id = NEW.current_revision_id AND p.commercial_revision = NEW.commercial_revision
                    AND p.evidence_hash = NEW.admission_evidence_hash AND p.valid_until = NEW.admission_valid_until
            ) THEN RAISE EXCEPTION 'economic admission proof missing' USING ERRCODE = '23514';
            END IF;
            RETURN NEW;
        END $$;
        -- The same transaction writes the immutable proof and state. Defer the FK-like
        -- cross-row check until commit so it is independent of EF's insertion order.
        CREATE CONSTRAINT TRIGGER trg_economic_require_admission_proof AFTER INSERT OR UPDATE ON promotion.campaign_execution_state
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_require_admission_proof();
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.campaign_economic_admission_proofs)
            THEN RAISE EXCEPTION 'Cannot downgrade while immutable admission proof evidence exists' USING ERRCODE = '23514';
            END IF;
        END $$;
        DROP TRIGGER trg_economic_require_admission_proof ON promotion.campaign_execution_state;
        DROP FUNCTION promotion.fn_economic_require_admission_proof();
        DROP TABLE promotion.campaign_economic_admission_proofs;
        """);
}
