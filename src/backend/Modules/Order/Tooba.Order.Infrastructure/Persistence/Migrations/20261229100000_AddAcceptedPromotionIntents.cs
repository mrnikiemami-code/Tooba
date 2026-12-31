using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Order.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Order.Infrastructure.Persistence.Migrations;

/// <summary>Order-owned immutable accepted Promotion intent and durable compensation receipt.</summary>
[DbContext(typeof(OrderDbContext))]
[Migration("20261229100000_AddAcceptedPromotionIntents")]
public partial class AddAcceptedPromotionIntents : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            CREATE TABLE IF NOT EXISTS "order".accepted_promotion_intents
            (
                intent_id uuid NOT NULL,
                operation_id uuid NOT NULL,
                claim_id uuid NOT NULL,
                checkout_id uuid NOT NULL,
                cart_id uuid NOT NULL,
                cart_version integer NOT NULL,
                intent_schema_version integer NOT NULL,
                customer_id uuid NOT NULL,
                actor_user_id uuid NOT NULL,
                store_id uuid NOT NULL,
                commerce_scope character varying(256) NOT NULL,
                accepted_plan_fingerprint character varying(256) NOT NULL,
                policy_version bigint NOT NULL,
                accepted_selections_json jsonb NOT NULL,
                status character varying(32) NOT NULL,
                promotion_reserve_receipt_json jsonb NULL,
                promotion_release_receipt_json jsonb NULL,
                last_failure_code character varying(128) NULL,
                accepted_at timestamp with time zone NOT NULL,
                updated_at timestamp with time zone NOT NULL,
                CONSTRAINT pk_accepted_promotion_intents PRIMARY KEY (intent_id),
                CONSTRAINT ck_order_promotion_intents_versions
                    CHECK (cart_version > 0 AND intent_schema_version > 0 AND policy_version > 0),
                CONSTRAINT ck_order_promotion_intents_status
                    CHECK (status IN ('Accepted','ReservePending','Reserved','CompensationPending','Released')),
                CONSTRAINT ck_order_promotion_intents_ids
                    CHECK (operation_id <> '00000000-0000-0000-0000-000000000000'
                       AND claim_id <> '00000000-0000-0000-0000-000000000000'
                       AND checkout_id <> '00000000-0000-0000-0000-000000000000'
                       AND customer_id <> '00000000-0000-0000-0000-000000000000'
                       AND actor_user_id <> '00000000-0000-0000-0000-000000000000'
                       AND store_id <> '00000000-0000-0000-0000-000000000000')
            );

            CREATE UNIQUE INDEX IF NOT EXISTS ux_accepted_promotion_intents_operation
                ON "order".accepted_promotion_intents (operation_id);
            CREATE UNIQUE INDEX IF NOT EXISTS ux_accepted_promotion_intents_claim
                ON "order".accepted_promotion_intents (claim_id);
            CREATE UNIQUE INDEX IF NOT EXISTS ux_accepted_promotion_intents_checkout
                ON "order".accepted_promotion_intents (checkout_id);
            CREATE INDEX IF NOT EXISTS ix_accepted_promotion_intents_customer_store_time
                ON "order".accepted_promotion_intents (customer_id, store_id, accepted_at);

            -- Accepted identity, selection and policy are immutable; only the state/receipt/failure
            -- columns may advance through the domain transition methods.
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

            DROP TRIGGER IF EXISTS trg_accepted_promotion_intent_identity
                ON "order".accepted_promotion_intents;
            CREATE TRIGGER trg_accepted_promotion_intent_identity
                BEFORE UPDATE ON "order".accepted_promotion_intents
                FOR EACH ROW EXECUTE FUNCTION "order".guard_accepted_promotion_intent_identity();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP TRIGGER IF EXISTS trg_accepted_promotion_intent_identity
                ON "order".accepted_promotion_intents;
            DROP FUNCTION IF EXISTS "order".reject_accepted_promotion_intent_delete();
            DROP FUNCTION IF EXISTS "order".guard_accepted_promotion_intent_identity();
            DROP TABLE IF EXISTS "order".accepted_promotion_intents;
            """);
    }
}
