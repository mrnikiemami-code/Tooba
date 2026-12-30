using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Order.Infrastructure.Persistence.Migrations;

/// <summary>Preserve durable rejected reserve outcomes and forbid compensation before a known reservation.</summary>
[DbContext(typeof(OrderDbContext))]
[Migration("20261229104000_OrderPromotionReserveOutcome")]
public sealed class OrderPromotionReserveOutcome : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            -- Old unknown commitments require owner reconciliation, never invented receipts.
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM "order".accepted_promotion_intents
                    WHERE status IN ('CompensationPending','Released') AND promotion_reserve_receipt_json IS NULL) THEN
                    RAISE EXCEPTION 'Cannot upgrade unresolved Order promotion compensation without reconciliation';
                END IF;
            END; $$;
            ALTER TABLE "order".accepted_promotion_intents DROP CONSTRAINT ck_order_promotion_intents_status;
            ALTER TABLE "order".accepted_promotion_intents ADD CONSTRAINT ck_order_promotion_intents_status
                CHECK (status IN ('Accepted','ReservePending','Reserved','CompensationPending','Released','Rejected'));
            ALTER TABLE "order".accepted_promotion_intents ADD CONSTRAINT ck_order_promotion_intents_reserve_outcome
                CHECK (((status IN ('Accepted','ReservePending') AND promotion_reserve_receipt_json IS NULL) OR (status IN ('Reserved','CompensationPending','Released','Rejected') AND promotion_reserve_receipt_json IS NOT NULL)) AND (status <> 'Rejected' OR (last_failure_code IS NOT NULL AND length(last_failure_code) > 0)));
            CREATE OR REPLACE FUNCTION "order".guard_accepted_promotion_intent_identity()
            RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE' THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.delete_forbidden'
                        USING ERRCODE = '23514';
                END IF;

                IF NEW.intent_id IS DISTINCT FROM OLD.intent_id
                   OR NEW.operation_id IS DISTINCT FROM OLD.operation_id
                   OR NEW.claim_id IS DISTINCT FROM OLD.claim_id
                   OR NEW.checkout_id IS DISTINCT FROM OLD.checkout_id
                   OR NEW.cart_id IS DISTINCT FROM OLD.cart_id
                   OR NEW.cart_version IS DISTINCT FROM OLD.cart_version
                   OR NEW.intent_schema_version IS DISTINCT FROM OLD.intent_schema_version
                   OR NEW.customer_id IS DISTINCT FROM OLD.customer_id
                   OR NEW.actor_user_id IS DISTINCT FROM OLD.actor_user_id
                   OR NEW.store_id IS DISTINCT FROM OLD.store_id
                   OR NEW.commerce_scope IS DISTINCT FROM OLD.commerce_scope
                   OR NEW.accepted_plan_fingerprint IS DISTINCT FROM OLD.accepted_plan_fingerprint
                   OR NEW.policy_version IS DISTINCT FROM OLD.policy_version
                   OR NEW.accepted_selections_json IS DISTINCT FROM OLD.accepted_selections_json
                   OR NEW.accepted_at IS DISTINCT FROM OLD.accepted_at THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.identity_immutable'
                        USING ERRCODE = '23514';
                END IF;

                IF OLD.status IN ('Released','Rejected') THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.terminal'
                        USING ERRCODE = '23514';
                END IF;

                IF NEW.status IS DISTINCT FROM OLD.status
                   AND NOT (
                       (OLD.status = 'Accepted' AND NEW.status = 'ReservePending')
                       OR (OLD.status = 'ReservePending' AND NEW.status IN ('Reserved','Rejected'))
                       OR (OLD.status = 'Reserved' AND NEW.status = 'CompensationPending')
                       OR (OLD.status = 'CompensationPending' AND NEW.status = 'Released')
                   ) THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.transition_invalid'
                        USING ERRCODE = '23514';
                END IF;

                IF OLD.promotion_reserve_receipt_json IS NOT NULL
                   AND NEW.promotion_reserve_receipt_json IS DISTINCT FROM OLD.promotion_reserve_receipt_json THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.reserve_receipt_immutable'
                        USING ERRCODE = '23514';
                END IF;
                IF NEW.promotion_reserve_receipt_json IS NOT NULL AND NEW.status NOT IN ('Reserved','CompensationPending','Released','Rejected') THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.reserve_receipt_state_invalid'
                        USING ERRCODE = '23514';
                END IF;

                IF NEW.status IN ('Reserved','CompensationPending','Released','Rejected') AND NEW.promotion_reserve_receipt_json IS NULL THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.reserve_receipt_required'
                        USING ERRCODE = '23514';
                END IF;

                IF NEW.status = 'Rejected' AND (NEW.last_failure_code IS NULL OR length(NEW.last_failure_code)=0) THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.rejection_required' USING ERRCODE = '23514';
                END IF;

                IF OLD.promotion_release_receipt_json IS NOT NULL
                   AND NEW.promotion_release_receipt_json IS DISTINCT FROM OLD.promotion_release_receipt_json THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.release_receipt_immutable'
                        USING ERRCODE = '23514';
                END IF;
                IF NEW.status = 'Released' AND NEW.promotion_release_receipt_json IS NULL THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.release_receipt_required'
                        USING ERRCODE = '23514';
                END IF;
                IF NEW.promotion_release_receipt_json IS NOT NULL AND NEW.status <> 'Released' THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.release_receipt_state_invalid'
                        USING ERRCODE = '23514';
                END IF;
                IF NEW.updated_at < OLD.updated_at THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.updated_at_regressed'
                        USING ERRCODE = '23514';
                END IF;

                RETURN NEW;
            END;
            $$;
            CREATE TRIGGER trg_accepted_promotion_intent_no_truncate
                BEFORE TRUNCATE ON "order".accepted_promotion_intents
                FOR EACH STATEMENT EXECUTE FUNCTION "order".reject_accepted_promotion_intent_delete();
            """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM "order".accepted_promotion_intents WHERE status = 'Rejected') THEN
                    RAISE EXCEPTION 'Cannot downgrade durable Order promotion rejection evidence';
                END IF;
            END; $$;
            DROP TRIGGER trg_accepted_promotion_intent_no_truncate ON "order".accepted_promotion_intents;
            ALTER TABLE "order".accepted_promotion_intents DROP CONSTRAINT ck_order_promotion_intents_reserve_outcome;
            ALTER TABLE "order".accepted_promotion_intents DROP CONSTRAINT ck_order_promotion_intents_status;
            ALTER TABLE "order".accepted_promotion_intents ADD CONSTRAINT ck_order_promotion_intents_status
                CHECK (status IN ('Accepted','ReservePending','Reserved','CompensationPending','Released'));
            CREATE OR REPLACE FUNCTION "order".guard_accepted_promotion_intent_identity()
            RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE' THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.delete_forbidden'
                        USING ERRCODE = '23514';
                END IF;

                IF NEW.intent_id IS DISTINCT FROM OLD.intent_id
                   OR NEW.operation_id IS DISTINCT FROM OLD.operation_id
                   OR NEW.claim_id IS DISTINCT FROM OLD.claim_id
                   OR NEW.checkout_id IS DISTINCT FROM OLD.checkout_id
                   OR NEW.cart_id IS DISTINCT FROM OLD.cart_id
                   OR NEW.cart_version IS DISTINCT FROM OLD.cart_version
                   OR NEW.intent_schema_version IS DISTINCT FROM OLD.intent_schema_version
                   OR NEW.customer_id IS DISTINCT FROM OLD.customer_id
                   OR NEW.actor_user_id IS DISTINCT FROM OLD.actor_user_id
                   OR NEW.store_id IS DISTINCT FROM OLD.store_id
                   OR NEW.commerce_scope IS DISTINCT FROM OLD.commerce_scope
                   OR NEW.accepted_plan_fingerprint IS DISTINCT FROM OLD.accepted_plan_fingerprint
                   OR NEW.policy_version IS DISTINCT FROM OLD.policy_version
                   OR NEW.accepted_selections_json IS DISTINCT FROM OLD.accepted_selections_json
                   OR NEW.accepted_at IS DISTINCT FROM OLD.accepted_at THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.identity_immutable'
                        USING ERRCODE = '23514';
                END IF;

                IF OLD.status = 'Released' THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.terminal'
                        USING ERRCODE = '23514';
                END IF;

                IF NEW.status IS DISTINCT FROM OLD.status
                   AND NOT (
                       (OLD.status = 'Accepted' AND NEW.status = 'ReservePending')
                       OR (OLD.status = 'ReservePending' AND NEW.status IN ('Reserved','CompensationPending'))
                       OR (OLD.status = 'Reserved' AND NEW.status = 'CompensationPending')
                       OR (OLD.status = 'CompensationPending' AND NEW.status = 'Released')
                   ) THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.transition_invalid'
                        USING ERRCODE = '23514';
                END IF;

                IF OLD.promotion_reserve_receipt_json IS NOT NULL
                   AND NEW.promotion_reserve_receipt_json IS DISTINCT FROM OLD.promotion_reserve_receipt_json THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.reserve_receipt_immutable'
                        USING ERRCODE = '23514';
                END IF;
                IF NEW.promotion_reserve_receipt_json IS NOT NULL AND NEW.status <> 'Reserved'
                   AND NEW.status <> 'CompensationPending' AND NEW.status <> 'Released' THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.reserve_receipt_state_invalid'
                        USING ERRCODE = '23514';
                END IF;

                IF NEW.status = 'Reserved' AND NEW.promotion_reserve_receipt_json IS NULL THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.reserve_receipt_required'
                        USING ERRCODE = '23514';
                END IF;

                IF OLD.promotion_release_receipt_json IS NOT NULL
                   AND NEW.promotion_release_receipt_json IS DISTINCT FROM OLD.promotion_release_receipt_json THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.release_receipt_immutable'
                        USING ERRCODE = '23514';
                END IF;
                IF NEW.status = 'Released' AND NEW.promotion_release_receipt_json IS NULL THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.release_receipt_required'
                        USING ERRCODE = '23514';
                END IF;
                IF NEW.promotion_release_receipt_json IS NOT NULL AND NEW.status <> 'Released' THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.release_receipt_state_invalid'
                        USING ERRCODE = '23514';
                END IF;
                IF NEW.updated_at < OLD.updated_at THEN
                    RAISE EXCEPTION 'order.accepted_promotion_intent.updated_at_regressed'
                        USING ERRCODE = '23514';
                END IF;

                RETURN NEW;
            END;
            $$;
            """);
}
