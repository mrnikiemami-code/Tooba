using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Order.Infrastructure.Persistence.Migrations;

/// <summary>Order-owned original H0 checkout capture. Forward-only; runtime activation requires
/// architect/owner approval, approved sensitive-data retention and the real continuation.</summary>
[DbContext(typeof(OrderDbContext))]
[Migration("20261231160000_AddPromotionCheckoutCaptures")]
public sealed class AddPromotionCheckoutCaptures : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(
            """
            CREATE TABLE "order".promotion_checkout_captures
            (
                operation_id uuid NOT NULL,
                intent_id uuid NOT NULL,
                claim_id uuid NOT NULL,
                checkout_id uuid NOT NULL,
                cart_id uuid NOT NULL,
                actor_user_id uuid NOT NULL,
                store_id uuid NOT NULL,
                cart_version integer NOT NULL,
                schema_version integer NOT NULL,
                acceptance_reference character varying(68) NOT NULL,
                payable_fingerprint character varying(64) NOT NULL,
                payload_fingerprint character varying(64) NOT NULL,
                payload text NOT NULL,
                captured_at_utc_ticks bigint NOT NULL,
                CONSTRAINT pk_promotion_checkout_captures PRIMARY KEY (operation_id),
                CONSTRAINT ck_order_promotion_checkout_capture_ids CHECK (operation_id <> '00000000-0000-0000-0000-000000000000' AND intent_id <> '00000000-0000-0000-0000-000000000000' AND claim_id <> '00000000-0000-0000-0000-000000000000' AND checkout_id <> '00000000-0000-0000-0000-000000000000' AND cart_id <> '00000000-0000-0000-0000-000000000000' AND actor_user_id <> '00000000-0000-0000-0000-000000000000' AND store_id <> '00000000-0000-0000-0000-000000000000'),
                CONSTRAINT ck_order_promotion_checkout_capture_versions CHECK (cart_version >= 0 AND schema_version = 1 AND captured_at_utc_ticks > 0),
                CONSTRAINT ck_order_promotion_checkout_capture_fingerprints CHECK (acceptance_reference ~ '^s15:[0-9a-f]{64}$' AND payable_fingerprint ~ '^[0-9a-f]{64}$' AND payload_fingerprint ~ '^[0-9a-f]{64}$' AND octet_length(payload) > 0)
            );

            CREATE UNIQUE INDEX ux_promotion_checkout_capture_intent
                ON "order".promotion_checkout_captures (intent_id);
            CREATE UNIQUE INDEX ux_promotion_checkout_capture_claim
                ON "order".promotion_checkout_captures (claim_id);
            CREATE UNIQUE INDEX ux_promotion_checkout_capture_checkout
                ON "order".promotion_checkout_captures (checkout_id);
            CREATE UNIQUE INDEX ux_promotion_checkout_capture_scope_cart
                ON "order".promotion_checkout_captures (store_id, actor_user_id, cart_id);

            -- Original identity and exact source bytes must survive a lost response or reserve outcome.
            -- Ordinary update/delete/truncate cannot regress the durable acceptance fence.
            CREATE FUNCTION "order".reject_promotion_checkout_capture_mutation()
            RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'order.promotion_checkout_capture.immutable' USING ERRCODE = '23514';
            END;
            $$;

            CREATE TRIGGER trg_promotion_checkout_capture_immutable
                BEFORE UPDATE OR DELETE ON "order".promotion_checkout_captures
                FOR EACH ROW EXECUTE FUNCTION "order".reject_promotion_checkout_capture_mutation();

            CREATE TRIGGER trg_promotion_checkout_capture_no_truncate
                BEFORE TRUNCATE ON "order".promotion_checkout_captures
                FOR EACH STATEMENT EXECUTE FUNCTION "order".reject_promotion_checkout_capture_mutation();
            """);

    // An admission-closed compatible binary, not dropped history, is the operational rollback.
    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("order.promotion.recovery_schema_forward_only");
}
