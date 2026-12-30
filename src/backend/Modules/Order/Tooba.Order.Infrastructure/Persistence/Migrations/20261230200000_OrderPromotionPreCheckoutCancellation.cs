using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Order.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Order.Infrastructure.Persistence.Migrations;

/// <summary>Explicit Order-owned pre-checkout cancellation, serialized with M's creation and expiry fence.</summary>
[DbContext(typeof(OrderDbContext))]
[Migration("20261230200000_OrderPromotionPreCheckoutCancellation")]
public sealed class OrderPromotionPreCheckoutCancellation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE "order".accepted_promotion_intents
                ADD COLUMN promotion_cancel_operation_id uuid NULL,
                ADD COLUMN promotion_cancel_event_id uuid NULL,
                ADD COLUMN promotion_cancelled_at timestamp with time zone NULL;
            ALTER TABLE "order".accepted_promotion_intents ADD CONSTRAINT ck_order_promotion_cancel_decision
                CHECK ((promotion_cancel_operation_id IS NULL AND promotion_cancel_event_id IS NULL AND promotion_cancelled_at IS NULL) OR (promotion_cancel_operation_id IS NOT NULL AND promotion_cancel_event_id IS NOT NULL AND promotion_cancelled_at IS NOT NULL AND promotion_cancel_operation_id <> operation_id AND promotion_cancel_operation_id <> '00000000-0000-0000-0000-000000000000' AND promotion_cancel_event_id <> '00000000-0000-0000-0000-000000000000' AND status IN ('CompensationPending','Released') AND promotion_expiry_barrier_at IS NULL AND promotion_checkout_created_at IS NULL AND promotion_lifecycle_fenced_at IS NOT NULL));
            CREATE UNIQUE INDEX ux_order_promotion_cancel_operation ON "order".accepted_promotion_intents(promotion_cancel_operation_id)
                WHERE promotion_cancel_operation_id IS NOT NULL;
            CREATE UNIQUE INDEX ux_order_promotion_cancel_event ON "order".accepted_promotion_intents(promotion_cancel_event_id)
                WHERE promotion_cancel_event_id IS NOT NULL;

            CREATE FUNCTION "order".guard_promotion_cancel_decision() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    IF NEW.promotion_cancel_operation_id IS NOT NULL OR NEW.promotion_cancel_event_id IS NOT NULL
                        OR NEW.promotion_cancelled_at IS NOT NULL THEN
                        RAISE EXCEPTION 'order.promotion_cancel.must_begin_empty' USING ERRCODE='23514';
                    END IF;
                    RETURN NEW;
                END IF;
                IF OLD.promotion_cancelled_at IS NOT NULL THEN
                    IF NEW.promotion_cancel_operation_id IS DISTINCT FROM OLD.promotion_cancel_operation_id
                        OR NEW.promotion_cancel_event_id IS DISTINCT FROM OLD.promotion_cancel_event_id
                        OR NEW.promotion_cancelled_at IS DISTINCT FROM OLD.promotion_cancelled_at THEN
                        RAISE EXCEPTION 'order.promotion_cancel.immutable' USING ERRCODE='23514';
                    END IF;
                    IF NEW.status = 'Released' AND OLD.status <> 'Released' THEN
                        IF NEW.promotion_release_receipt_json IS NULL
                            OR (NEW.promotion_release_receipt_json->>'operationId')::uuid IS DISTINCT FROM OLD.promotion_cancel_operation_id
                            OR (NEW.promotion_release_receipt_json->>'claimId')::uuid IS DISTINCT FROM OLD.claim_id
                            OR (NEW.promotion_release_receipt_json->>'checkoutId')::uuid IS DISTINCT FROM OLD.checkout_id
                            OR (NEW.promotion_release_receipt_json->>'claimVersion')::bigint IS DISTINCT FROM 2::bigint
                            OR (NEW.promotion_release_receipt_json->>'expiresAt')::timestamptz IS DISTINCT FROM
                                (OLD.promotion_reserve_receipt_json->>'expiresAt')::timestamptz
                            OR NEW.promotion_release_receipt_json->>'eventId' IS NULL
                            OR (NEW.promotion_release_receipt_json->>'eventId')::uuid = '00000000-0000-0000-0000-000000000000'::uuid THEN
                            RAISE EXCEPTION 'order.promotion_cancel.receipt_mismatch' USING ERRCODE='23514';
                        END IF;
                    END IF;
                    RETURN NEW;
                END IF;
                IF NEW.promotion_cancelled_at IS NULL THEN RETURN NEW; END IF;
                IF pg_is_in_recovery() OR current_setting('transaction_isolation') <> 'read committed'
                    OR OLD.status NOT IN ('Reserved','CompensationPending') OR NEW.status <> 'CompensationPending'
                    OR OLD.promotion_lifecycle_fenced_at IS NULL OR OLD.promotion_checkout_created_at IS NOT NULL
                    OR OLD.promotion_expiry_barrier_at IS NOT NULL OR OLD.promotion_reserve_receipt_json IS NULL
                    OR NEW.promotion_cancelled_at < OLD.promotion_lifecycle_fenced_at
                    OR NEW.promotion_cancelled_at > clock_timestamp()
                    OR EXISTS (SELECT 1 FROM "order".checkouts c WHERE c.checkout_id=OLD.checkout_id) THEN
                    RAISE EXCEPTION 'order.promotion_cancel.not_proved' USING ERRCODE='23514';
                END IF;
                RETURN NEW;
            END;
            $$;
            CREATE TRIGGER trg_promotion_cancel_decision BEFORE INSERT OR UPDATE ON "order".accepted_promotion_intents
                FOR EACH ROW EXECUTE FUNCTION "order".guard_promotion_cancel_decision();

            -- Even if the expiry worker has not run, a stale hold cannot authorize checkout creation.
            CREATE OR REPLACE FUNCTION "order".prevent_barred_promotion_checkout() RETURNS trigger
            LANGUAGE plpgsql AS $$
            DECLARE accepted "order".accepted_promotion_intents%ROWTYPE;
            BEGIN
                IF TG_OP = 'UPDATE' AND NEW.checkout_id = OLD.checkout_id THEN RETURN NEW; END IF;
                -- A V2 checkout ID must already have its immutable unique intent.
                -- Old checkout IDs have no row; one indexed point lookup, no table scan.
                SELECT * INTO accepted FROM "order".accepted_promotion_intents
                    WHERE checkout_id = NEW.checkout_id FOR UPDATE;
                IF NOT FOUND THEN RETURN NEW; END IF;
                IF accepted.promotion_expiry_barrier_at IS NOT NULL OR accepted.promotion_lifecycle_fenced_at IS NULL
                    OR accepted.promotion_checkout_created_at IS NOT NULL OR accepted.status <> 'Reserved'
                    OR accepted.promotion_cancelled_at IS NOT NULL
                    OR accepted.promotion_reserve_receipt_json->>'expiresAt' IS NULL
                    OR (accepted.promotion_reserve_receipt_json->>'expiresAt')::timestamptz <= clock_timestamp()
                    OR accepted.cart_id <> NEW.cart_id OR accepted.actor_user_id <> NEW.placed_by_user_id THEN
                    RAISE EXCEPTION 'order.promotion_barrier.checkout_forbidden' USING ERRCODE = '23514';
                END IF;
                -- One-way creation witness remains even if an Order is later cancelled/deleted.
                UPDATE "order".accepted_promotion_intents SET promotion_checkout_created_at=clock_timestamp()
                    WHERE intent_id=accepted.intent_id;
                RETURN NEW;
            END;
            $$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM "order".accepted_promotion_intents WHERE promotion_cancelled_at IS NOT NULL) THEN
                    RAISE EXCEPTION 'order.promotion_cancel.downgrade_forbidden' USING ERRCODE='23514';
                END IF;
            END $$;
            CREATE OR REPLACE FUNCTION "order".prevent_barred_promotion_checkout() RETURNS trigger
            LANGUAGE plpgsql AS $$
            DECLARE accepted "order".accepted_promotion_intents%ROWTYPE;
            BEGIN
                IF TG_OP = 'UPDATE' AND NEW.checkout_id = OLD.checkout_id THEN RETURN NEW; END IF;
                -- A V2 checkout ID must already have its immutable unique intent.
                -- Old checkout IDs have no row; one indexed point lookup, no table scan.
                SELECT * INTO accepted FROM "order".accepted_promotion_intents
                    WHERE checkout_id = NEW.checkout_id FOR UPDATE;
                IF NOT FOUND THEN RETURN NEW; END IF;
                IF accepted.promotion_expiry_barrier_at IS NOT NULL OR accepted.promotion_lifecycle_fenced_at IS NULL
                    OR accepted.promotion_checkout_created_at IS NOT NULL OR accepted.status <> 'Reserved'
                    OR accepted.cart_id <> NEW.cart_id OR accepted.actor_user_id <> NEW.placed_by_user_id THEN
                    RAISE EXCEPTION 'order.promotion_barrier.checkout_forbidden' USING ERRCODE = '23514';
                END IF;
                -- One-way creation witness remains even if an Order is later cancelled/deleted.
                UPDATE "order".accepted_promotion_intents SET promotion_checkout_created_at=clock_timestamp()
                    WHERE intent_id=accepted.intent_id;
                RETURN NEW;
            END;
            $$;
            DROP TRIGGER trg_promotion_cancel_decision ON "order".accepted_promotion_intents;
            DROP FUNCTION "order".guard_promotion_cancel_decision();
            DROP INDEX "order".ux_order_promotion_cancel_operation;
            DROP INDEX "order".ux_order_promotion_cancel_event;
            ALTER TABLE "order".accepted_promotion_intents DROP CONSTRAINT ck_order_promotion_cancel_decision,
                DROP COLUMN promotion_cancel_operation_id, DROP COLUMN promotion_cancel_event_id, DROP COLUMN promotion_cancelled_at;
            """);
    }
}
