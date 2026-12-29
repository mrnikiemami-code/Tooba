using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>M2 additive protected coupon tables. No data import or economic activation.
/// SQL triggers are migration-managed, as in M1; relational metadata is in the frozen snapshot.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261229133000_PromotionProtectedCouponLedger")]
public sealed class PromotionProtectedCouponLedger : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE promotion.promotion_coupon_rotation (
            scope_fingerprint text NOT NULL,
            generation bigint NOT NULL,
            current_key_version integer NOT NULL,
            previous_key_version integer,
            previous_until timestamp with time zone,
            updated_at timestamp with time zone NOT NULL,
            CONSTRAINT pk_coupon_rotation PRIMARY KEY (scope_fingerprint),
            CONSTRAINT ck_coupon_rotation_identity CHECK (scope_fingerprint ~ '^[0-9a-f]{64}$' AND generation > 0 AND current_key_version > 0),
            CONSTRAINT ck_coupon_rotation_previous CHECK ((previous_key_version IS NULL AND previous_until IS NULL) OR (previous_key_version IS NOT NULL AND previous_until IS NOT NULL AND previous_key_version > 0 AND previous_key_version < current_key_version))
        );
        
        
        CREATE TABLE promotion.promotion_coupon_tokens (
            token_id uuid NOT NULL,
            scope_fingerprint text NOT NULL,
            campaign_id uuid NOT NULL,
            revision_id uuid NOT NULL,
            commercial_revision bigint NOT NULL,
            policy_version bigint NOT NULL,
            policy_fingerprint text NOT NULL,
            access_mode integer NOT NULL,
            actor_user_id uuid,
            customer_id uuid,
            guest_binding uuid,
            quota_mode integer NOT NULL,
            use_limit bigint,
            reuse_mode integer NOT NULL,
            issued_at timestamp with time zone NOT NULL,
            valid_from timestamp with time zone NOT NULL,
            valid_until timestamp with time zone NOT NULL,
            revoked_at timestamp with time zone,
            reserved_uses bigint NOT NULL,
            spent_uses bigint NOT NULL,
            version bigint NOT NULL,
            CONSTRAINT pk_coupon_tokens PRIMARY KEY (token_id),
            CONSTRAINT ck_coupon_token_identity CHECK (token_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND revision_id <> '00000000-0000-0000-0000-000000000000'::uuid AND scope_fingerprint ~ '^[0-9a-f]{64}$' AND policy_fingerprint ~ '^[0-9a-f]{64}$' AND commercial_revision > 0 AND policy_version > 0 AND version > 0),
            CONSTRAINT ck_coupon_token_access CHECK ((access_mode = 1 AND actor_user_id IS NULL AND customer_id IS NULL AND guest_binding IS NULL) OR (access_mode = 2 AND ((actor_user_id IS NULL) <> (guest_binding IS NULL) AND (actor_user_id IS NULL OR actor_user_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (customer_id IS NULL OR customer_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (guest_binding IS NULL OR guest_binding <> '00000000-0000-0000-0000-000000000000'::uuid)))),
            CONSTRAINT ck_coupon_token_quota CHECK (reserved_uses >= 0 AND spent_uses >= 0 AND reserved_uses::numeric + spent_uses::numeric <= 9223372036854775807 AND ((quota_mode = 1 AND use_limit IS NOT NULL AND use_limit = 1 AND reserved_uses::numeric + spent_uses::numeric <= 1) OR (quota_mode = 2 AND use_limit IS NOT NULL AND use_limit > 0 AND reserved_uses::numeric + spent_uses::numeric <= use_limit) OR (quota_mode = 3 AND use_limit IS NULL))),
            CONSTRAINT ck_coupon_token_reuse CHECK (reuse_mode IN (1,2)),
            CONSTRAINT ck_coupon_token_window CHECK (valid_from < valid_until AND issued_at < valid_until AND (revoked_at IS NULL OR revoked_at >= issued_at)),
            CONSTRAINT fk_coupon_token_publication FOREIGN KEY (campaign_id, revision_id) REFERENCES promotion.campaign_publications (campaign_id, revision_id) ON DELETE RESTRICT
        );
        CREATE INDEX ix_coupon_token_scope_publication ON promotion.promotion_coupon_tokens (scope_fingerprint, campaign_id, revision_id);
        CREATE INDEX ix_coupon_token_publication ON promotion.promotion_coupon_tokens (campaign_id, revision_id);
        
        CREATE TABLE promotion.promotion_coupon_lookup (
            key_version integer NOT NULL,
            digest bytea NOT NULL,
            token_id uuid NOT NULL,
            rotation_generation bigint NOT NULL,
            created_at timestamp with time zone NOT NULL,
            CONSTRAINT pk_coupon_lookup PRIMARY KEY (key_version, digest),
            CONSTRAINT ck_coupon_lookup_identity CHECK (key_version > 0 AND octet_length(digest) = 32 AND token_id <> '00000000-0000-0000-0000-000000000000'::uuid AND rotation_generation > 0),
            CONSTRAINT fk_coupon_lookup_token FOREIGN KEY (token_id) REFERENCES promotion.promotion_coupon_tokens (token_id) ON DELETE RESTRICT
        );
        CREATE UNIQUE INDEX ux_coupon_lookup_token_version ON promotion.promotion_coupon_lookup (token_id, key_version);
        
        CREATE TABLE promotion.promotion_coupon_bindings (
            reference_id uuid NOT NULL,
            token_id uuid NOT NULL,
            actor_user_id uuid,
            customer_id uuid,
            guest_binding uuid,
            cart_id uuid NOT NULL,
            cart_version integer NOT NULL,
            valid_from timestamp with time zone NOT NULL,
            valid_until timestamp with time zone NOT NULL,
            CONSTRAINT pk_coupon_bindings PRIMARY KEY (reference_id),
            CONSTRAINT ck_coupon_binding_identity CHECK (reference_id <> '00000000-0000-0000-0000-000000000000'::uuid AND token_id <> '00000000-0000-0000-0000-000000000000'::uuid AND cart_id <> '00000000-0000-0000-0000-000000000000'::uuid AND cart_version > 0 AND ((actor_user_id IS NULL) <> (guest_binding IS NULL) AND (actor_user_id IS NULL OR actor_user_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (customer_id IS NULL OR customer_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (guest_binding IS NULL OR guest_binding <> '00000000-0000-0000-0000-000000000000'::uuid))),
            CONSTRAINT ck_coupon_binding_window CHECK (valid_from < valid_until),
            CONSTRAINT fk_coupon_binding_token FOREIGN KEY (token_id) REFERENCES promotion.promotion_coupon_tokens (token_id) ON DELETE RESTRICT
        );
        CREATE INDEX ix_coupon_binding_token ON promotion.promotion_coupon_bindings (token_id);
        CREATE INDEX ix_coupon_binding_expiry ON promotion.promotion_coupon_bindings (valid_until, reference_id);
        
        CREATE TABLE promotion.promotion_coupon_redemptions (
            claim_id uuid NOT NULL,
            campaign_id uuid NOT NULL,
            token_id uuid NOT NULL,
            reference_id uuid NOT NULL,
            frozen_reuse integer NOT NULL,
            status text NOT NULL,
            claim_version bigint NOT NULL,
            reserve_operation_id uuid NOT NULL,
            reserved_at timestamp with time zone NOT NULL,
            terminal_operation_id uuid,
            terminal_at timestamp with time zone,
            spent_use boolean NOT NULL,
            CONSTRAINT pk_coupon_redemptions PRIMARY KEY (claim_id),
            CONSTRAINT ck_coupon_redemption_identity CHECK (claim_id <> '00000000-0000-0000-0000-000000000000'::uuid AND campaign_id <> '00000000-0000-0000-0000-000000000000'::uuid AND token_id <> '00000000-0000-0000-0000-000000000000'::uuid AND reference_id <> '00000000-0000-0000-0000-000000000000'::uuid AND reserve_operation_id <> '00000000-0000-0000-0000-000000000000'::uuid AND (terminal_operation_id IS NULL OR terminal_operation_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND frozen_reuse IN (1,2)),
            CONSTRAINT ck_coupon_redemption_state CHECK ((status = 'reserved' AND claim_version = 1 AND terminal_operation_id IS NULL AND terminal_at IS NULL AND NOT spent_use) OR (status IN ('committed','released','expired') AND claim_version = 2 AND terminal_operation_id IS NOT NULL AND terminal_operation_id <> reserve_operation_id AND terminal_at IS NOT NULL AND terminal_at >= reserved_at AND spent_use = (status = 'committed' OR frozen_reuse = 2))),
            CONSTRAINT fk_coupon_redemption_member FOREIGN KEY (claim_id, campaign_id) REFERENCES promotion.promotion_claim_campaigns (claim_id, campaign_id) ON DELETE RESTRICT,
            CONSTRAINT fk_coupon_redemption_token FOREIGN KEY (token_id) REFERENCES promotion.promotion_coupon_tokens (token_id) ON DELETE RESTRICT,
            CONSTRAINT fk_coupon_redemption_binding FOREIGN KEY (reference_id) REFERENCES promotion.promotion_coupon_bindings (reference_id) ON DELETE RESTRICT
        );
        CREATE INDEX ix_coupon_redemption_member ON promotion.promotion_coupon_redemptions (claim_id, campaign_id);
        CREATE INDEX ix_coupon_redemption_token ON promotion.promotion_coupon_redemptions (token_id, status);
        CREATE INDEX ix_coupon_redemption_binding ON promotion.promotion_coupon_redemptions (reference_id);
        
        CREATE TABLE promotion.promotion_coupon_movements (
            claim_id uuid NOT NULL,
            transition_version bigint NOT NULL,
            token_id uuid NOT NULL,
            token_version bigint NOT NULL,
            operation_id uuid NOT NULL,
            kind text NOT NULL,
            reserved_delta bigint NOT NULL,
            spent_delta bigint NOT NULL,
            occurred_at timestamp with time zone NOT NULL,
            CONSTRAINT pk_coupon_movements PRIMARY KEY (claim_id, transition_version),
            CONSTRAINT ck_coupon_movement_identity CHECK (claim_id <> '00000000-0000-0000-0000-000000000000'::uuid AND operation_id <> '00000000-0000-0000-0000-000000000000'::uuid AND token_id <> '00000000-0000-0000-0000-000000000000'::uuid AND token_version > 1),
            CONSTRAINT ck_coupon_movement_delta CHECK ((transition_version = 1 AND kind = 'reserve' AND reserved_delta = 1 AND spent_delta = 0) OR (transition_version = 2 AND kind IN ('commit','release','expire') AND reserved_delta = -1 AND ((kind = 'commit' AND spent_delta = 1) OR (kind IN ('release','expire') AND spent_delta IN (0,1))))),
            CONSTRAINT fk_coupon_movement_redemption FOREIGN KEY (claim_id) REFERENCES promotion.promotion_coupon_redemptions (claim_id) ON DELETE RESTRICT,
            CONSTRAINT fk_coupon_movement_token FOREIGN KEY (token_id) REFERENCES promotion.promotion_coupon_tokens (token_id) ON DELETE RESTRICT
        );
        CREATE UNIQUE INDEX ux_coupon_movement_token_version ON promotion.promotion_coupon_movements (token_id, token_version);
        
        
        -- SQL-only defense in depth. These guards never approve a coupon, call an owner,
        -- export legacy text, scan history, or replace the authenticated writer.
        CREATE FUNCTION promotion.fn_coupon_rotation_guard() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP = 'DELETE' THEN
                RAISE EXCEPTION 'coupon rotation evidence is immutable' USING ERRCODE = '23514';
            ELSIF TG_OP = 'INSERT' THEN
                IF NEW.generation <> 1 OR NEW.previous_key_version IS NOT NULL THEN
                    RAISE EXCEPTION 'invalid initial coupon rotation' USING ERRCODE = '23514';
                END IF;
            ELSE
                IF NEW.scope_fingerprint <> OLD.scope_fingerprint OR NEW.generation <> OLD.generation + 1
                    OR NEW.updated_at < OLD.updated_at OR NEW.updated_at > clock_timestamp() OR NOT (
                      (NEW.current_key_version > OLD.current_key_version
                         AND NEW.previous_key_version IS NOT NULL AND NEW.previous_key_version = OLD.current_key_version
                         AND NEW.previous_until IS NOT NULL AND NEW.previous_until > NEW.updated_at
                         AND (OLD.previous_until IS NULL OR OLD.previous_until <= clock_timestamp()))
                      OR (NEW.current_key_version = OLD.current_key_version AND OLD.previous_until IS NOT NULL
                         AND OLD.previous_until <= clock_timestamp() AND NEW.previous_key_version IS NULL AND NEW.previous_until IS NULL)
                    ) THEN
                    RAISE EXCEPTION 'invalid coupon rotation transition' USING ERRCODE = '23514';
                END IF;
            END IF;
            RETURN NEW;
        END;
        $$;
        
        CREATE FUNCTION promotion.fn_coupon_token_guard() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP = 'DELETE' THEN
                RAISE EXCEPTION 'coupon token evidence is immutable' USING ERRCODE = '23514';
            ELSIF TG_OP = 'INSERT' THEN
                -- No unproved opening balance, no invented publication, no legacy text import.
                IF NEW.version <> 1 OR NEW.reserved_uses <> 0 OR NEW.spent_uses <> 0 OR NEW.revoked_at IS NOT NULL
                    OR NOT EXISTS (
                        SELECT 1 FROM promotion.campaign_publications p
                        JOIN promotion.campaign_execution_state s ON s.campaign_id=p.campaign_id AND s.current_revision_id=p.revision_id
                        WHERE p.campaign_id=NEW.campaign_id AND p.revision_id=NEW.revision_id
                            AND p.scope_fingerprint=NEW.scope_fingerprint AND p.policy_version=NEW.policy_version
                            AND p.policy_fingerprint=NEW.policy_fingerprint AND p.deployment_id IS NOT NULL
                            AND s.commercial_revision=NEW.commercial_revision
                    ) THEN RAISE EXCEPTION 'invalid coupon token issuance' USING ERRCODE = '23514'; END IF;
            ELSE
                IF (to_jsonb(OLD) - ARRAY['reserved_uses','spent_uses','version','revoked_at'])
                        IS DISTINCT FROM (to_jsonb(NEW) - ARRAY['reserved_uses','spent_uses','version','revoked_at'])
                    OR NEW.version <> OLD.version + 1 OR NOT (
                        -- A revoke is one separate monotone version (existing holds can still finish).
                        (OLD.revoked_at IS NULL AND NEW.revoked_at IS NOT NULL
                            AND NEW.reserved_uses=OLD.reserved_uses AND NEW.spent_uses=OLD.spent_uses)
                        OR (NEW.revoked_at IS NOT DISTINCT FROM OLD.revoked_at AND (
                            (OLD.revoked_at IS NULL AND NEW.reserved_uses::numeric=OLD.reserved_uses::numeric+1
                                AND NEW.spent_uses=OLD.spent_uses)
                            OR (NEW.reserved_uses::numeric=OLD.reserved_uses::numeric-1
                                AND NEW.spent_uses::numeric-OLD.spent_uses::numeric IN (0,1))
                        ))
                    ) THEN RAISE EXCEPTION 'invalid coupon token transition' USING ERRCODE = '23514'; END IF;
            END IF;
            RETURN NEW;
        END;
        $$;
        
        CREATE FUNCTION promotion.fn_coupon_alias_guard() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            -- Writer must take this scope's rotation fence before token/bucket locks and must
            -- check all active aliases for the submitted canonical code before inserting.
            -- The database enforces the generation/current-version fence even if a caller omits it.
            PERFORM 1 FROM promotion.promotion_coupon_rotation r
                JOIN promotion.promotion_coupon_tokens t ON t.scope_fingerprint=r.scope_fingerprint
                WHERE t.token_id=NEW.token_id AND r.generation=NEW.rotation_generation
                    AND r.current_key_version=NEW.key_version AND t.revoked_at IS NULL
                FOR SHARE OF r;
            IF NOT FOUND THEN RAISE EXCEPTION 'coupon alias rotation fence' USING ERRCODE = '23514'; END IF;
            RETURN NEW;
        END;
        $$;
        
        CREATE FUNCTION promotion.fn_coupon_binding_guard() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NOT EXISTS (
                SELECT 1 FROM promotion.promotion_coupon_tokens t WHERE t.token_id=NEW.token_id
                    AND t.revoked_at IS NULL AND t.valid_from <= NEW.valid_from AND t.valid_until >= NEW.valid_until
                    AND NEW.valid_from <= clock_timestamp() AND NEW.valid_until > clock_timestamp()
                    AND (t.access_mode=1 OR (t.actor_user_id IS NOT DISTINCT FROM NEW.actor_user_id
                        AND t.customer_id IS NOT DISTINCT FROM NEW.customer_id AND t.guest_binding IS NOT DISTINCT FROM NEW.guest_binding))
                    AND (t.use_limit IS NULL OR t.reserved_uses::numeric+t.spent_uses::numeric<t.use_limit)
            ) THEN RAISE EXCEPTION 'coupon binding denied' USING ERRCODE = '23514'; END IF;
            RETURN NEW;
        END;
        $$;
        
        CREATE FUNCTION promotion.fn_coupon_redemption_guard() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP = 'DELETE' THEN
                RAISE EXCEPTION 'coupon redemption evidence is immutable' USING ERRCODE = '23514';
            ELSIF TG_OP = 'INSERT' THEN
                IF NEW.status <> 'reserved' OR NOT EXISTS (
                    SELECT 1 FROM promotion.promotion_coupon_tokens t
                    JOIN promotion.promotion_coupon_bindings b ON b.token_id=t.token_id
                    JOIN promotion.promotion_claim_campaigns m ON m.claim_id=NEW.claim_id AND m.campaign_id=t.campaign_id
                    JOIN promotion.promotion_claims c ON c.claim_id=m.claim_id
                    WHERE t.token_id=NEW.token_id AND b.reference_id=NEW.reference_id AND NEW.campaign_id=t.campaign_id
                        AND t.revision_id=m.revision_id AND t.commercial_revision=m.commercial_revision
                        AND t.policy_version=m.policy_version AND t.policy_fingerprint=m.policy_fingerprint
                        AND t.scope_fingerprint=c.scope_fingerprint AND t.policy_version=c.policy_version
                        AND t.policy_fingerprint=c.policy_fingerprint AND t.reuse_mode=NEW.frozen_reuse
                        AND b.actor_user_id IS NOT DISTINCT FROM c.actor_user_id
                        AND b.customer_id IS NOT DISTINCT FROM c.customer_id AND b.guest_binding IS NOT DISTINCT FROM c.guest_binding
                        AND b.cart_id=c.cart_id AND b.cart_version=c.cart_version
                        AND c.status='reserved' AND c.version=1 AND c.created_at=NEW.reserved_at
                        AND t.revoked_at IS NULL AND b.valid_from <= NEW.reserved_at AND b.valid_until >= c.expires_at
                        AND NEW.reserved_at < b.valid_until AND clock_timestamp() < b.valid_until
                        AND t.valid_from <= NEW.reserved_at AND t.valid_until >= c.expires_at
                ) THEN RAISE EXCEPTION 'coupon redemption binding denied' USING ERRCODE = '23514'; END IF;
            ELSE
                IF OLD.status <> 'reserved' OR NEW.status NOT IN ('committed','released','expired')
                    OR (to_jsonb(OLD) - ARRAY['status','claim_version','terminal_operation_id','terminal_at','spent_use'])
                        IS DISTINCT FROM (to_jsonb(NEW) - ARRAY['status','claim_version','terminal_operation_id','terminal_at','spent_use'])
                    THEN RAISE EXCEPTION 'invalid coupon redemption transition' USING ERRCODE = '23514'; END IF;
            END IF;
            RETURN NEW;
        END;
        $$;
        
        CREATE FUNCTION promotion.fn_coupon_movement_guard() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NOT EXISTS (
                SELECT 1 FROM promotion.promotion_coupon_redemptions r
                JOIN promotion.promotion_coupon_tokens t ON t.token_id=r.token_id
                WHERE r.claim_id=NEW.claim_id AND t.token_id=NEW.token_id AND t.version=NEW.token_version AND (
                    (NEW.transition_version=1 AND NEW.operation_id=r.reserve_operation_id AND NEW.occurred_at=r.reserved_at)
                    OR (NEW.transition_version=2 AND NEW.operation_id=r.terminal_operation_id AND NEW.occurred_at=r.terminal_at
                        AND NEW.spent_delta=CASE WHEN r.spent_use THEN 1 ELSE 0 END
                        AND NEW.kind=CASE r.status WHEN 'committed' THEN 'commit' WHEN 'released' THEN 'release' WHEN 'expired' THEN 'expire' END)
                )
            ) THEN RAISE EXCEPTION 'coupon movement evidence mismatch' USING ERRCODE = '23514'; END IF;
            RETURN NEW;
        END;
        $$;
        
        -- Deferred, fixed indexed lookups only. Match the final claim state and both versions'
        -- journal evidence at transaction commit; do not iterate token history.
        CREATE FUNCTION promotion.fn_coupon_counter_evidence_guard() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NOT EXISTS (
                SELECT 1 FROM promotion.promotion_coupon_movements m
                    WHERE m.token_id=NEW.token_id AND m.token_version=NEW.version
                        AND m.reserved_delta::numeric=NEW.reserved_uses::numeric-OLD.reserved_uses::numeric
                        AND m.spent_delta::numeric=NEW.spent_uses::numeric-OLD.spent_uses::numeric
            ) THEN RAISE EXCEPTION 'coupon counter movement missing' USING ERRCODE = '23514'; END IF;
            RETURN NEW;
        END;
        $$;

        CREATE FUNCTION promotion.fn_coupon_evidence_guard() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE r promotion.promotion_coupon_redemptions%ROWTYPE;
        BEGIN
            SELECT * INTO r FROM promotion.promotion_coupon_redemptions WHERE claim_id=NEW.claim_id;
            IF NOT FOUND THEN
                IF TG_TABLE_NAME='promotion_claims' THEN RETURN NEW; END IF;
                RAISE EXCEPTION 'coupon redemption evidence missing' USING ERRCODE = '23514';
            END IF;
            IF NOT EXISTS (
                SELECT 1 FROM promotion.promotion_claims c
                WHERE c.claim_id=r.claim_id AND c.version=r.claim_version AND c.created_at=r.reserved_at
                    AND c.terminal_at IS NOT DISTINCT FROM r.terminal_at
                    AND c.status=CASE r.status WHEN 'committed' THEN 'consumed' ELSE r.status END
            ) OR NOT EXISTS (
                SELECT 1 FROM promotion.promotion_coupon_movements m
                    WHERE m.claim_id=r.claim_id AND m.transition_version=1
                        AND m.operation_id=r.reserve_operation_id AND m.occurred_at=r.reserved_at
            ) OR (r.claim_version=2 AND NOT EXISTS (
                SELECT 1 FROM promotion.promotion_coupon_movements m
                    WHERE m.claim_id=r.claim_id AND m.transition_version=2
                        AND m.operation_id=r.terminal_operation_id AND m.occurred_at=r.terminal_at
            )) THEN RAISE EXCEPTION 'coupon claim or movement mismatch' USING ERRCODE = '23514'; END IF;
            RETURN NEW;
        END;
        $$;
        
        CREATE TRIGGER trg_coupon_rotation_guard BEFORE INSERT OR UPDATE OR DELETE ON promotion.promotion_coupon_rotation
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_coupon_rotation_guard();
        CREATE TRIGGER trg_coupon_token_guard BEFORE INSERT OR UPDATE OR DELETE ON promotion.promotion_coupon_tokens
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_coupon_token_guard();
        CREATE TRIGGER trg_coupon_alias_guard BEFORE INSERT ON promotion.promotion_coupon_lookup
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_coupon_alias_guard();
        CREATE TRIGGER trg_coupon_alias_immutable BEFORE UPDATE OR DELETE ON promotion.promotion_coupon_lookup
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE TRIGGER trg_coupon_binding_guard BEFORE INSERT ON promotion.promotion_coupon_bindings
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_coupon_binding_guard();
        CREATE TRIGGER trg_coupon_binding_immutable BEFORE UPDATE ON promotion.promotion_coupon_bindings
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE TRIGGER trg_coupon_redemption_guard BEFORE INSERT OR UPDATE OR DELETE ON promotion.promotion_coupon_redemptions
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_coupon_redemption_guard();
        CREATE TRIGGER trg_coupon_movement_guard BEFORE INSERT ON promotion.promotion_coupon_movements
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_coupon_movement_guard();
        CREATE TRIGGER trg_coupon_movement_immutable BEFORE UPDATE OR DELETE ON promotion.promotion_coupon_movements
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE CONSTRAINT TRIGGER trg_coupon_counter_evidence AFTER UPDATE ON promotion.promotion_coupon_tokens
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
            WHEN (OLD.reserved_uses IS DISTINCT FROM NEW.reserved_uses OR OLD.spent_uses IS DISTINCT FROM NEW.spent_uses)
            EXECUTE FUNCTION promotion.fn_coupon_counter_evidence_guard();
        CREATE CONSTRAINT TRIGGER trg_coupon_redemption_evidence AFTER INSERT OR UPDATE ON promotion.promotion_coupon_redemptions
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION promotion.fn_coupon_evidence_guard();
        CREATE CONSTRAINT TRIGGER trg_coupon_claim_evidence AFTER UPDATE ON promotion.promotion_claims
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (OLD.status IS DISTINCT FROM NEW.status)
            EXECUTE FUNCTION promotion.fn_coupon_evidence_guard();
        CREATE TRIGGER trg_coupon_no_truncate BEFORE TRUNCATE ON promotion.promotion_coupon_rotation
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE TRIGGER trg_coupon_no_truncate BEFORE TRUNCATE ON promotion.promotion_coupon_tokens
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE TRIGGER trg_coupon_no_truncate BEFORE TRUNCATE ON promotion.promotion_coupon_lookup
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE TRIGGER trg_coupon_no_truncate BEFORE TRUNCATE ON promotion.promotion_coupon_bindings
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE TRIGGER trg_coupon_no_truncate BEFORE TRUNCATE ON promotion.promotion_coupon_redemptions
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
        CREATE TRIGGER trg_coupon_no_truncate BEFORE TRUNCATE ON promotion.promotion_coupon_movements
            FOR EACH STATEMENT EXECUTE FUNCTION promotion.fn_economic_immutable();
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.promotion_coupon_rotation)
                OR EXISTS (SELECT 1 FROM promotion.promotion_coupon_tokens)
                OR EXISTS (SELECT 1 FROM promotion.promotion_coupon_lookup)
                OR EXISTS (SELECT 1 FROM promotion.promotion_coupon_bindings)
                OR EXISTS (SELECT 1 FROM promotion.promotion_coupon_redemptions)
                OR EXISTS (SELECT 1 FROM promotion.promotion_coupon_movements)
            THEN RAISE EXCEPTION 'Cannot downgrade while coupon evidence exists' USING ERRCODE = '23514'; END IF;
        END $$;
        DROP TRIGGER trg_coupon_claim_evidence ON promotion.promotion_claims;
        DROP TRIGGER trg_coupon_redemption_evidence ON promotion.promotion_coupon_redemptions;
        DROP FUNCTION promotion.fn_coupon_evidence_guard();
        DROP TABLE promotion.promotion_coupon_movements;
        DROP TABLE promotion.promotion_coupon_redemptions;
        DROP TABLE promotion.promotion_coupon_bindings;
        DROP TABLE promotion.promotion_coupon_lookup;
        DROP TABLE promotion.promotion_coupon_tokens;
        DROP TABLE promotion.promotion_coupon_rotation;
        DROP FUNCTION promotion.fn_coupon_counter_evidence_guard();
        DROP FUNCTION promotion.fn_coupon_movement_guard();
        DROP FUNCTION promotion.fn_coupon_redemption_guard();
        DROP FUNCTION promotion.fn_coupon_binding_guard();
        DROP FUNCTION promotion.fn_coupon_alias_guard();
        DROP FUNCTION promotion.fn_coupon_token_guard();
        DROP FUNCTION promotion.fn_coupon_rotation_guard();
        """);
}
