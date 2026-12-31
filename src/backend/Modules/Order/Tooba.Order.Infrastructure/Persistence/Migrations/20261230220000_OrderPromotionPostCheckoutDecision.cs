using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Order.Infrastructure.Persistence;

namespace Tooba.Order.Infrastructure.Persistence.Migrations;

/// <summary>One irreversible, independently recoverable V2 decision after actual checkout creation.</summary>
[DbContext(typeof(OrderDbContext))]
[Migration("20261230220000_OrderPromotionPostCheckoutDecision")]
public sealed class OrderPromotionPostCheckoutDecision : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "order".accepted_promotion_intents
            ADD COLUMN promotion_post_checkout_operation_id uuid NULL,
            ADD COLUMN promotion_post_checkout_event_id uuid NULL,
            ADD COLUMN promotion_post_checkout_order_id uuid NULL,
            ADD COLUMN promotion_post_checkout_at timestamp with time zone NULL,
            ADD COLUMN promotion_post_checkout_decision_json jsonb NULL,
            ADD COLUMN promotion_post_checkout_receipt_json jsonb NULL;
        ALTER TABLE "order".accepted_promotion_intents ADD CONSTRAINT ck_order_promotion_post_checkout
            CHECK ((promotion_post_checkout_operation_id IS NULL AND promotion_post_checkout_event_id IS NULL AND promotion_post_checkout_order_id IS NULL AND promotion_post_checkout_at IS NULL AND promotion_post_checkout_decision_json IS NULL AND promotion_post_checkout_receipt_json IS NULL) OR (promotion_post_checkout_operation_id IS NOT NULL AND promotion_post_checkout_event_id IS NOT NULL AND promotion_post_checkout_at IS NOT NULL AND promotion_post_checkout_decision_json IS NOT NULL AND promotion_post_checkout_operation_id <> operation_id AND promotion_post_checkout_operation_id <> '00000000-0000-0000-0000-000000000000' AND promotion_post_checkout_event_id <> '00000000-0000-0000-0000-000000000000' AND (promotion_post_checkout_order_id IS NULL OR promotion_post_checkout_order_id <> '00000000-0000-0000-0000-000000000000') AND status = 'Reserved' AND promotion_lifecycle_fenced_at IS NOT NULL AND promotion_checkout_created_at IS NOT NULL AND promotion_expiry_barrier_at IS NULL AND promotion_cancelled_at IS NULL));
        CREATE UNIQUE INDEX ux_order_promotion_post_checkout_operation
            ON "order".accepted_promotion_intents(promotion_post_checkout_operation_id)
            WHERE promotion_post_checkout_operation_id IS NOT NULL;
        CREATE UNIQUE INDEX ux_order_promotion_post_checkout_event
            ON "order".accepted_promotion_intents(promotion_post_checkout_event_id)
            WHERE promotion_post_checkout_event_id IS NOT NULL;

        CREATE FUNCTION "order".guard_promotion_post_checkout_decision() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE decision jsonb; receipt jsonb;
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW.promotion_post_checkout_operation_id IS NOT NULL THEN
                    RAISE EXCEPTION 'order.promotion_terminal.must_begin_empty' USING ERRCODE='23514';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD.promotion_post_checkout_operation_id IS NOT NULL THEN
                IF ROW(NEW.promotion_post_checkout_operation_id,NEW.promotion_post_checkout_event_id,
                       NEW.promotion_post_checkout_order_id,NEW.promotion_post_checkout_at,NEW.promotion_post_checkout_decision_json)
                    IS DISTINCT FROM
                    ROW(OLD.promotion_post_checkout_operation_id,OLD.promotion_post_checkout_event_id,
                       OLD.promotion_post_checkout_order_id,OLD.promotion_post_checkout_at,OLD.promotion_post_checkout_decision_json)
                    OR NEW.status IS DISTINCT FROM OLD.status
                    OR (OLD.promotion_post_checkout_receipt_json IS NOT NULL AND NEW.promotion_post_checkout_receipt_json
                        IS DISTINCT FROM OLD.promotion_post_checkout_receipt_json) THEN
                    RAISE EXCEPTION 'order.promotion_terminal.immutable' USING ERRCODE='23514';
                END IF;
                IF OLD.promotion_post_checkout_receipt_json IS NULL AND NEW.promotion_post_checkout_receipt_json IS NOT NULL THEN
                    receipt := NEW.promotion_post_checkout_receipt_json;
                    decision := OLD.promotion_post_checkout_decision_json;
                    IF jsonb_typeof(receipt) IS DISTINCT FROM 'object'
                        OR (receipt->>'operationId')::uuid IS DISTINCT FROM OLD.promotion_post_checkout_operation_id
                        OR (receipt->>'claimId')::uuid IS DISTINCT FROM OLD.claim_id
                        OR (receipt->>'checkoutId')::uuid IS DISTINCT FROM OLD.checkout_id
                        OR (receipt->>'claimVersion')::bigint IS DISTINCT FROM 2::bigint
                        OR (receipt->>'expiresAt')::timestamptz IS DISTINCT FROM (OLD.promotion_reserve_receipt_json->>'expiresAt')::timestamptz
                        OR receipt->>'status' IS DISTINCT FROM (CASE decision->>'operation' WHEN '1' THEN 'Consumed' WHEN '2' THEN 'Released' END)
                        OR receipt->>'eventId' IS NULL
                        OR (receipt->>'eventId')::uuid = '00000000-0000-0000-0000-000000000000'::uuid THEN
                        RAISE EXCEPTION 'order.promotion_terminal.receipt_mismatch' USING ERRCODE='23514';
                    END IF;
                END IF;
                RETURN NEW;
            END IF;
            IF NEW.promotion_post_checkout_operation_id IS NULL THEN RETURN NEW; END IF;
            decision := NEW.promotion_post_checkout_decision_json;
            IF pg_is_in_recovery() OR current_setting('transaction_isolation') <> 'read committed'
                OR OLD.status <> 'Reserved' OR NEW.status <> 'Reserved' OR OLD.promotion_checkout_created_at IS NULL
                OR OLD.promotion_lifecycle_fenced_at IS NULL OR OLD.promotion_cancelled_at IS NOT NULL
                OR OLD.promotion_expiry_barrier_at IS NOT NULL OR OLD.promotion_reserve_receipt_json IS NULL
                OR NEW.promotion_post_checkout_receipt_json IS NOT NULL
                OR NEW.promotion_post_checkout_at < OLD.promotion_checkout_created_at
                OR NEW.promotion_post_checkout_at > clock_timestamp()
                OR (decision->>'operation' = '1' AND NEW.promotion_post_checkout_at >= (OLD.promotion_reserve_receipt_json->>'expiresAt')::timestamptz)
                OR jsonb_typeof(decision) IS DISTINCT FROM 'object'
                OR decision->>'acceptedFingerprint' IS DISTINCT FROM OLD.accepted_plan_fingerprint
                OR COALESCE(decision->>'sellerSetFingerprint','') !~ '^[0-9A-F]{64}$'
                OR NOT COALESCE((decision->>'operation' = '1' AND decision->>'reason' = '0'
                        AND NEW.promotion_post_checkout_order_id IS NOT NULL)
                    OR (decision->>'operation' = '2' AND decision->>'reason' IN ('1','2','3')
                        AND (decision->>'reason' <> '3' OR NEW.promotion_post_checkout_order_id IS NOT NULL)),false)
                OR NOT EXISTS (SELECT 1 FROM "order".checkouts c WHERE c.checkout_id=OLD.checkout_id
                    AND c.cart_id=OLD.cart_id AND c.placed_by_user_id=OLD.actor_user_id AND c.buyer_party_id=OLD.customer_id)
                OR NOT EXISTS (SELECT 1 FROM "order".seller_orders s WHERE s.checkout_id=OLD.checkout_id)
                OR EXISTS (SELECT 1 FROM "order".seller_orders s WHERE s.checkout_id=OLD.checkout_id
                    AND ((decision->>'operation' = '2' AND s.status <> 'Cancelled')
                        OR (decision->>'operation' = '1' AND s.status = 'Cancelled')))
                OR (NEW.promotion_post_checkout_order_id IS NOT NULL AND NOT EXISTS
                    (SELECT 1 FROM "order".seller_orders s WHERE s.seller_order_id=NEW.promotion_post_checkout_order_id
                        AND s.checkout_id=OLD.checkout_id)) THEN
                RAISE EXCEPTION 'order.promotion_terminal.not_proved' USING ERRCODE='23514';
            END IF;
            RETURN NEW;
        END; $$;
        CREATE TRIGGER trg_promotion_post_checkout_decision BEFORE INSERT OR UPDATE
            ON "order".accepted_promotion_intents FOR EACH ROW EXECUTE FUNCTION "order".guard_promotion_post_checkout_decision();

        -- V2 only: same exact intent row serializes seller membership changes and any
        -- restore of a cancelled order with a checkout-wide release, and competing state
        -- mutation during pending Commit. V1 has one indexed miss, no history scan/global lock.
        CREATE FUNCTION "order".guard_promotion_post_checkout_sellers() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE accepted "order".accepted_promotion_intents%ROWTYPE;
                checkout uuid;
        BEGIN
            IF TG_OP = 'UPDATE' THEN
                IF NEW.checkout_id = OLD.checkout_id AND NEW.seller_order_id = OLD.seller_order_id
                    AND NEW.status = OLD.status THEN RETURN NEW; END IF;
            END IF;
            IF TG_OP = 'INSERT' THEN checkout := NEW.checkout_id; ELSE checkout := OLD.checkout_id; END IF;
            SELECT * INTO accepted FROM "order".accepted_promotion_intents WHERE checkout_id=checkout FOR UPDATE;
            IF FOUND AND accepted.promotion_post_checkout_operation_id IS NOT NULL THEN
                IF TG_OP <> 'UPDATE' THEN
                    RAISE EXCEPTION 'order.promotion_terminal.seller_change_forbidden' USING ERRCODE='23514';
                END IF;
                IF NEW.checkout_id IS DISTINCT FROM OLD.checkout_id OR NEW.seller_order_id IS DISTINCT FROM OLD.seller_order_id
                    OR (accepted.promotion_post_checkout_decision_json->>'operation' = '2' AND NEW.status <> 'Cancelled')
                    OR (accepted.promotion_post_checkout_decision_json->>'operation' = '1'
                        AND accepted.promotion_post_checkout_receipt_json IS NULL AND NEW.status <> OLD.status) THEN
                    RAISE EXCEPTION 'order.promotion_terminal.seller_change_forbidden' USING ERRCODE='23514';
                END IF;
            END IF;
            IF TG_OP = 'UPDATE' THEN
                IF NEW.checkout_id IS DISTINCT FROM OLD.checkout_id THEN
                    SELECT * INTO accepted FROM "order".accepted_promotion_intents WHERE checkout_id=NEW.checkout_id FOR UPDATE;
                    IF FOUND AND accepted.promotion_post_checkout_operation_id IS NOT NULL THEN
                        RAISE EXCEPTION 'order.promotion_terminal.seller_change_forbidden' USING ERRCODE='23514';
                    END IF;
                END IF;
            END IF;
            IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
            RETURN NEW;
        END; $$;
        CREATE TRIGGER trg_promotion_post_checkout_sellers BEFORE INSERT OR UPDATE OF checkout_id, seller_order_id, status OR DELETE
            ON "order".seller_orders FOR EACH ROW EXECUTE FUNCTION "order".guard_promotion_post_checkout_sellers();
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM "order".accepted_promotion_intents WHERE promotion_post_checkout_operation_id IS NOT NULL) THEN
                RAISE EXCEPTION 'order.promotion_terminal.downgrade_forbidden' USING ERRCODE='23514';
            END IF;
        END $$;
        DROP TRIGGER trg_promotion_post_checkout_sellers ON "order".seller_orders;
        DROP FUNCTION "order".guard_promotion_post_checkout_sellers();
        DROP TRIGGER trg_promotion_post_checkout_decision ON "order".accepted_promotion_intents;
        DROP FUNCTION "order".guard_promotion_post_checkout_decision();
        DROP INDEX "order".ux_order_promotion_post_checkout_operation;
        DROP INDEX "order".ux_order_promotion_post_checkout_event;
        ALTER TABLE "order".accepted_promotion_intents DROP CONSTRAINT ck_order_promotion_post_checkout,
            DROP COLUMN promotion_post_checkout_operation_id,
            DROP COLUMN promotion_post_checkout_event_id,
            DROP COLUMN promotion_post_checkout_order_id,
            DROP COLUMN promotion_post_checkout_at,
            DROP COLUMN promotion_post_checkout_decision_json,
            DROP COLUMN promotion_post_checkout_receipt_json;
        """);
}
