using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Claim notification identity is durable economic evidence. PostgreSQL-only JSON
/// expression indexes are intentionally migration-managed (EF cannot model their expressions).</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261229132000_PromotionScopedClaimNotifications")]
public sealed class PromotionScopedClaimNotifications : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.outbox_messages WHERE event_type IN ('promotion.claim.reserved.v1','promotion.claim.terminal.v1')
                AND (payload::jsonb->>'scopeFingerprint' IS NULL OR payload::jsonb->>'scopeFingerprint' !~ '^[0-9a-f]{64}$'))
            THEN RAISE EXCEPTION 'Unscoped claim notification evidence requires explicit owner reconciliation' USING ERRCODE='23514'; END IF;
        END $$;
        CREATE INDEX ix_pclaim_outbox_scope ON promotion.outbox_messages ((payload::jsonb->>'scopeFingerprint'),id)
            WHERE event_type IN ('promotion.claim.reserved.v1','promotion.claim.terminal.v1');
        CREATE UNIQUE INDEX ux_pclaim_outbox_version ON promotion.outbox_messages
            ((payload::jsonb->>'claimId'),(payload::jsonb->>'claimVersion'))
            WHERE event_type IN ('promotion.claim.reserved.v1','promotion.claim.terminal.v1');
        CREATE FUNCTION promotion.fn_claim_outbox_evidence() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE body jsonb := NEW.payload::jsonb;
        BEGIN
            IF NOT EXISTS (
                SELECT 1 FROM promotion.promotion_claims c
                JOIN promotion.promotion_claim_campaigns m ON m.claim_id=c.claim_id
                JOIN promotion.campaign_publications p ON p.campaign_id=m.campaign_id AND p.revision_id=m.revision_id
                WHERE c.claim_id=(body->>'claimId')::uuid AND c.scope_fingerprint=body->>'scopeFingerprint'
                  AND p.scope_fingerprint=c.scope_fingerprint
                  AND c.checkout_id=(body->>'checkoutId')::uuid AND m.campaign_id=(body->>'campaignId')::uuid
                  AND c.expires_at=(body->>'expiresAt')::timestamptz
                  AND NEW.deployment_id=p.deployment_id AND NEW.edition=p.edition AND NEW.tenant_id IS NOT DISTINCT FROM p.tenant_id
                  AND NEW.version=1
                  AND ((NEW.event_type='promotion.claim.reserved.v1' AND body->>'claimVersion'='1' AND NEW.occurred_at=c.created_at)
                    OR (NEW.event_type='promotion.claim.terminal.v1' AND body->>'claimVersion'='2' AND c.version=2
                        AND body->>'terminalState'=c.status AND body->>'orderId' IS NOT DISTINCT FROM c.consumed_order_id::text
                        AND NEW.occurred_at=c.terminal_at)))
            THEN RAISE EXCEPTION 'Claim notification does not match durable claim evidence' USING ERRCODE='23514'; END IF;
            RETURN NULL;
        END $$;
        -- EF may stage the unrelated outbox entity before the claim/membership insert.
        -- Validate the final transaction, never a partially staged unit.
        CREATE CONSTRAINT TRIGGER trg_claim_outbox_evidence AFTER INSERT ON promotion.outbox_messages
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
            WHEN (NEW.event_type IN ('promotion.claim.reserved.v1','promotion.claim.terminal.v1'))
            EXECUTE FUNCTION promotion.fn_claim_outbox_evidence();
        CREATE FUNCTION promotion.fn_claim_outbox_immutable() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP='DELETE' THEN
                IF OLD.event_type IN ('promotion.claim.reserved.v1','promotion.claim.terminal.v1')
                THEN RAISE EXCEPTION 'Claim notification evidence is immutable' USING ERRCODE='23514'; END IF;
                RETURN OLD;
            END IF;
            IF (OLD.event_type IN ('promotion.claim.reserved.v1','promotion.claim.terminal.v1')
                 OR NEW.event_type IN ('promotion.claim.reserved.v1','promotion.claim.terminal.v1'))
                AND (to_jsonb(NEW)-ARRAY['processed_at','attempt_count','next_attempt_at','dead_lettered_at','last_error','locked_until'])
                    IS DISTINCT FROM (to_jsonb(OLD)-ARRAY['processed_at','attempt_count','next_attempt_at','dead_lettered_at','last_error','locked_until'])
            THEN RAISE EXCEPTION 'Claim notification evidence is immutable' USING ERRCODE='23514'; END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER trg_claim_outbox_immutable BEFORE UPDATE OR DELETE ON promotion.outbox_messages
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_claim_outbox_immutable();
        CREATE FUNCTION promotion.fn_claim_outbox_no_truncate() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF EXISTS (SELECT 1 FROM promotion.outbox_messages WHERE event_type IN ('promotion.claim.reserved.v1','promotion.claim.terminal.v1'))
            THEN RAISE EXCEPTION 'Claim notification evidence cannot be truncated' USING ERRCODE='23514'; END IF;
            RETURN NULL;
        END $$;
        CREATE TRIGGER trg_claim_outbox_no_truncate BEFORE TRUNCATE ON promotion.outbox_messages
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_claim_outbox_no_truncate();
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE promotion.outbox_messages IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.outbox_messages WHERE event_type IN ('promotion.claim.reserved.v1','promotion.claim.terminal.v1'))
            THEN RAISE EXCEPTION 'Cannot downgrade claim notification evidence' USING ERRCODE='23514'; END IF;
        END $$;
        DROP TRIGGER trg_claim_outbox_no_truncate ON promotion.outbox_messages;
        DROP FUNCTION promotion.fn_claim_outbox_no_truncate();
        DROP TRIGGER trg_claim_outbox_immutable ON promotion.outbox_messages;
        DROP FUNCTION promotion.fn_claim_outbox_immutable();
        DROP TRIGGER trg_claim_outbox_evidence ON promotion.outbox_messages;
        DROP FUNCTION promotion.fn_claim_outbox_evidence();
        DROP INDEX promotion.ux_pclaim_outbox_version;
        DROP INDEX promotion.ix_pclaim_outbox_scope;
        """);
}
