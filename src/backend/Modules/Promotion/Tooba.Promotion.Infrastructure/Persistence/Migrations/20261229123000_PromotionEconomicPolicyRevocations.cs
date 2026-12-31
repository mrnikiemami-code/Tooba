using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Permanent local denial of an exact revoked policy identity; no policy approval or financial seed.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261229123000_PromotionEconomicPolicyRevocations")]
public sealed class PromotionEconomicPolicyRevocations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE promotion.campaign_economic_policy_revocations (
            scope_fingerprint text NOT NULL,
            policy_version bigint NOT NULL,
            policy_fingerprint text NOT NULL,
            proof_reference text NOT NULL,
            revoked_at timestamptz NOT NULL,
            CONSTRAINT pk_economic_policy_revocations PRIMARY KEY (scope_fingerprint, policy_version, policy_fingerprint),
            CONSTRAINT ck_economic_revocation_identity CHECK (scope_fingerprint ~ '^[0-9a-f]{64}$' AND policy_version > 0 AND policy_fingerprint ~ '^[0-9a-f]{64}$' AND char_length(btrim(proof_reference)) > 0)
        );
        CREATE TRIGGER trg_economic_revocation_immutable BEFORE UPDATE OR DELETE ON promotion.campaign_economic_policy_revocations
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE TRIGGER trg_economic_revocation_no_truncate BEFORE TRUNCATE ON promotion.campaign_economic_policy_revocations
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE TRIGGER trg_economic_revocation_fence BEFORE INSERT ON promotion.campaign_economic_policy_revocations
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_generation_trigger();

        CREATE INDEX ix_cpub_policy_scope ON promotion.campaign_publications (scope_fingerprint, policy_version, policy_fingerprint);
        -- Set-based closure is mandatory even for a direct SQL insert; existing state triggers
        -- fence the generation and emit the old publication's routed outbox transactionally.
        CREATE FUNCTION promotion.fn_economic_policy_revocation_close() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            UPDATE promotion.campaign_execution_state s
            SET admission_open = false, admission_evidence_hash = NULL, admission_valid_until = NULL,
                epoch = s.epoch + 1, updated_at = statement_timestamp()
            FROM promotion.campaign_publications p
            JOIN revoked_policies r ON r.scope_fingerprint = p.scope_fingerprint
                AND r.policy_version = p.policy_version AND r.policy_fingerprint = p.policy_fingerprint
            WHERE p.campaign_id = s.campaign_id AND p.revision_id = s.current_revision_id
                AND s.admission_open;
            RETURN NULL;
        END $$;
        CREATE TRIGGER trg_economic_policy_revocation_close AFTER INSERT ON promotion.campaign_economic_policy_revocations
            REFERENCING NEW TABLE AS revoked_policies FOR EACH STATEMENT
            EXECUTE FUNCTION promotion.fn_economic_policy_revocation_close();

        CREATE FUNCTION promotion.fn_economic_reject_revoked_policy() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW.admission_open AND EXISTS (
                SELECT 1 FROM promotion.campaign_publications p
                JOIN promotion.campaign_economic_policy_revocations r
                    ON r.scope_fingerprint = p.scope_fingerprint AND r.policy_version = p.policy_version
                    AND r.policy_fingerprint = p.policy_fingerprint
                WHERE p.campaign_id = NEW.campaign_id AND p.revision_id = NEW.current_revision_id
            ) THEN RAISE EXCEPTION 'economic policy revoked' USING ERRCODE = '23514';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER trg_economic_reject_revoked_policy BEFORE INSERT OR UPDATE ON promotion.campaign_execution_state
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_reject_revoked_policy();
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.campaign_economic_policy_revocations)
            THEN RAISE EXCEPTION 'Cannot downgrade while policy revocation evidence exists' USING ERRCODE = '23514';
            END IF;
        END $$;
        DROP TRIGGER trg_economic_reject_revoked_policy ON promotion.campaign_execution_state;
        DROP FUNCTION promotion.fn_economic_reject_revoked_policy();
        DROP TABLE promotion.campaign_economic_policy_revocations;
        DROP FUNCTION promotion.fn_economic_policy_revocation_close();
        DROP INDEX promotion.ix_cpub_policy_scope;
        """);
}
