using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Order.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Order.Infrastructure.Persistence.Migrations;

/// <summary>Monotone, same-row Order expiry barrier. New checkout creation for the accepted
/// checkout ID serializes with the barrier through the existing unique intent row.</summary>
[DbContext(typeof(OrderDbContext))]
[Migration("20261230190000_OrderPromotionExpiryBarrier")]
public sealed class OrderPromotionExpiryBarrier : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE "order".accepted_promotion_intents
                ADD COLUMN promotion_expiry_barrier_at timestamp with time zone NULL,
                ADD COLUMN promotion_lifecycle_fenced_at timestamp with time zone NULL,
                ADD COLUMN promotion_checkout_created_at timestamp with time zone NULL;
            -- Existing intents lack continuous lifecycle evidence and remain NULL.
            ALTER TABLE "order".accepted_promotion_intents ALTER COLUMN promotion_lifecycle_fenced_at SET DEFAULT clock_timestamp();

            CREATE FUNCTION "order".guard_promotion_expiry_barrier() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    IF NEW.promotion_expiry_barrier_at IS NOT NULL OR NEW.promotion_checkout_created_at IS NOT NULL THEN
                        RAISE EXCEPTION 'order.promotion_barrier.must_begin_empty' USING ERRCODE = '23514';
                    END IF;
                    NEW.promotion_lifecycle_fenced_at := clock_timestamp();
                    RETURN NEW;
                END IF;
                IF NEW.promotion_lifecycle_fenced_at IS DISTINCT FROM OLD.promotion_lifecycle_fenced_at
                    OR (OLD.promotion_checkout_created_at IS NOT NULL
                        AND NEW.promotion_checkout_created_at IS DISTINCT FROM OLD.promotion_checkout_created_at)
                    OR (NEW.promotion_checkout_created_at IS NOT NULL AND OLD.promotion_expiry_barrier_at IS NOT NULL) THEN
                    RAISE EXCEPTION 'order.promotion_lifecycle.immutable' USING ERRCODE = '23514';
                END IF;
                IF OLD.promotion_expiry_barrier_at IS NOT NULL THEN
                    IF NEW.promotion_expiry_barrier_at IS DISTINCT FROM OLD.promotion_expiry_barrier_at THEN
                        RAISE EXCEPTION 'order.promotion_barrier.immutable' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END IF;
                IF NEW.promotion_expiry_barrier_at IS NULL THEN RETURN NEW; END IF;
                IF pg_is_in_recovery() OR current_setting('transaction_isolation') <> 'read committed'
                    OR OLD.status <> 'Reserved' OR NEW.status <> OLD.status
                    OR OLD.promotion_lifecycle_fenced_at IS NULL
                    OR NEW.promotion_checkout_created_at IS NOT NULL
                    OR OLD.promotion_reserve_receipt_json IS NULL
                    OR OLD.promotion_reserve_receipt_json->>'expiresAt' IS NULL
                    OR NEW.promotion_expiry_barrier_at < (OLD.promotion_reserve_receipt_json->>'expiresAt')::timestamptz
                    OR NEW.promotion_expiry_barrier_at > clock_timestamp()
                    OR EXISTS (SELECT 1 FROM "order".checkouts c WHERE c.checkout_id = OLD.checkout_id) THEN
                    RAISE EXCEPTION 'order.promotion_barrier.not_proved' USING ERRCODE = '23514';
                END IF;
                RETURN NEW;
            END;
            $$;
            CREATE TRIGGER trg_promotion_expiry_barrier
                BEFORE INSERT OR UPDATE ON "order".accepted_promotion_intents
                FOR EACH ROW EXECUTE FUNCTION "order".guard_promotion_expiry_barrier();

            CREATE FUNCTION "order".prevent_barred_promotion_checkout() RETURNS trigger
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
            CREATE TRIGGER trg_prevent_barred_promotion_checkout
                BEFORE INSERT OR UPDATE OF checkout_id ON "order".checkouts
                FOR EACH ROW EXECUTE FUNCTION "order".prevent_barred_promotion_checkout();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Never silently erase a durable veto after a claim may have expired.
        migrationBuilder.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM "order".accepted_promotion_intents WHERE promotion_expiry_barrier_at IS NOT NULL OR promotion_checkout_created_at IS NOT NULL) THEN
                    RAISE EXCEPTION 'order.promotion_barrier.downgrade_forbidden' USING ERRCODE = '23514';
                END IF;
            END $$;
            DROP TRIGGER trg_prevent_barred_promotion_checkout ON "order".checkouts;
            DROP FUNCTION "order".prevent_barred_promotion_checkout();
            DROP TRIGGER trg_promotion_expiry_barrier ON "order".accepted_promotion_intents;
            DROP FUNCTION "order".guard_promotion_expiry_barrier();
            ALTER TABLE "order".accepted_promotion_intents DROP COLUMN promotion_expiry_barrier_at,
                DROP COLUMN promotion_lifecycle_fenced_at, DROP COLUMN promotion_checkout_created_at;
            """);
    }
}
