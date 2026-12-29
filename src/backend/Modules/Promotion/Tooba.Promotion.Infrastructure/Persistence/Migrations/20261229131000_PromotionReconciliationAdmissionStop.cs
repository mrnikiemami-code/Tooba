using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Durable monotone scoped stop plus bounded reconciliation cursor indexes.
/// No financial data is rewritten, and a downgrade cannot remove a live incident latch.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261229131000_PromotionReconciliationAdmissionStop")]
public sealed class PromotionReconciliationAdmissionStop : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE promotion.promotion_reconciliation_stops (
            scope_fingerprint text NOT NULL,
            observed_at timestamp with time zone NOT NULL,
            stopped_at timestamp with time zone NOT NULL,
            fault_mask integer NOT NULL,
            finding_count integer NOT NULL,
            CONSTRAINT pk_promotion_reconciliation_stops PRIMARY KEY (scope_fingerprint),
            CONSTRAINT ck_prestop_scope CHECK (scope_fingerprint ~ '^[0-9a-f]{64}$'),
            CONSTRAINT ck_prestop_fault CHECK (fault_mask BETWEEN 1 AND 63 AND finding_count > 0 AND observed_at <= stopped_at)
        );
        CREATE TRIGGER trg_reconciliation_stop_immutable BEFORE UPDATE OR DELETE ON promotion.promotion_reconciliation_stops
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE TRIGGER trg_reconciliation_stop_no_truncate BEFORE TRUNCATE ON promotion.promotion_reconciliation_stops
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE FUNCTION promotion.fn_reconciliation_stop_fence() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            PERFORM 1 FROM promotion.promotion_generation WHERE id=1 FOR UPDATE;
            IF NOT FOUND THEN RAISE EXCEPTION 'Reconciliation generation absent' USING ERRCODE='23514'; END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER trg_reconciliation_stop_fence BEFORE INSERT ON promotion.promotion_reconciliation_stops
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_reconciliation_stop_fence();
        CREATE FUNCTION promotion.fn_reconciliation_claim_admission() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            PERFORM 1 FROM promotion.promotion_generation WHERE id=1 FOR SHARE;
            IF NOT FOUND OR EXISTS (SELECT 1 FROM promotion.promotion_reconciliation_stops s
                WHERE s.scope_fingerprint=NEW.scope_fingerprint)
            THEN RAISE EXCEPTION 'Promotion claim admission unavailable' USING ERRCODE='23514'; END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER trg_reconciliation_claim_admission BEFORE INSERT ON promotion.promotion_claims
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_reconciliation_claim_admission();
        CREATE FUNCTION promotion.fn_reconciliation_publication_admission() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW.admission_open AND EXISTS (
                SELECT 1 FROM promotion.campaign_publications p JOIN promotion.promotion_reconciliation_stops s
                    ON s.scope_fingerprint=p.scope_fingerprint
                WHERE p.campaign_id=NEW.campaign_id AND p.revision_id=NEW.current_revision_id)
            THEN RAISE EXCEPTION 'Promotion publication admission unavailable' USING ERRCODE='23514'; END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER trg_reconciliation_publication_admission BEFORE INSERT OR UPDATE ON promotion.campaign_execution_state
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_reconciliation_publication_admission();
        CREATE INDEX ix_pclaim_scope_claim ON promotion.promotion_claims(scope_fingerprint,claim_id);
        CREATE INDEX ix_cpub_scope_campaign ON promotion.campaign_publications(scope_fingerprint,campaign_id);
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE promotion.promotion_reconciliation_stops IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.promotion_reconciliation_stops)
            THEN RAISE EXCEPTION 'Cannot downgrade active reconciliation incident latch' USING ERRCODE='23514'; END IF;
        END $$;
        DROP INDEX promotion.ix_cpub_scope_campaign;
        DROP INDEX promotion.ix_pclaim_scope_claim;
        DROP TRIGGER trg_reconciliation_publication_admission ON promotion.campaign_execution_state;
        DROP FUNCTION promotion.fn_reconciliation_publication_admission();
        DROP TRIGGER trg_reconciliation_claim_admission ON promotion.promotion_claims;
        DROP FUNCTION promotion.fn_reconciliation_claim_admission();
        DROP TABLE promotion.promotion_reconciliation_stops;
        DROP FUNCTION promotion.fn_reconciliation_stop_fence();
        """);
}
