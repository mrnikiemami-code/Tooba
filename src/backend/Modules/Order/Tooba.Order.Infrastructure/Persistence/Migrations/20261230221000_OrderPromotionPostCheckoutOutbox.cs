using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Order.Infrastructure.Persistence;

namespace Tooba.Order.Infrastructure.Persistence.Migrations;

/// <summary>Require the matching Order notification to commit atomically with each new decision.</summary>
[DbContext(typeof(OrderDbContext))]
[Migration("20261230221000_OrderPromotionPostCheckoutOutbox")]
public sealed class OrderPromotionPostCheckoutOutbox : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION "order".guard_promotion_post_checkout_outbox() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM "order".outbox_messages o WHERE o.id=NEW.promotion_post_checkout_event_id
                AND o.event_type='order.promotion_post_checkout_decided.v1' AND o.version=1
                AND o.occurred_at=NEW.promotion_post_checkout_at
                AND (o.payload::jsonb->>'reserveOperationId')::uuid=NEW.operation_id
                AND (o.payload::jsonb->>'intentId')::uuid=NEW.intent_id
                AND (o.payload::jsonb->>'claimId')::uuid=NEW.claim_id
                AND (o.payload::jsonb->>'checkoutId')::uuid=NEW.checkout_id
                AND (o.payload::jsonb->>'cartId')::uuid=NEW.cart_id
                AND (o.payload::jsonb->>'terminalOperationId')::uuid=NEW.promotion_post_checkout_operation_id) THEN
                RAISE EXCEPTION 'order.promotion_terminal.outbox_required' USING ERRCODE='23514';
            END IF;
            RETURN NULL;
        END; $$;
        CREATE CONSTRAINT TRIGGER trg_promotion_post_checkout_outbox
            AFTER UPDATE ON "order".accepted_promotion_intents DEFERRABLE INITIALLY DEFERRED
            FOR EACH ROW WHEN (OLD.promotion_post_checkout_operation_id IS NULL AND NEW.promotion_post_checkout_operation_id IS NOT NULL)
            EXECUTE FUNCTION "order".guard_promotion_post_checkout_outbox();
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TRIGGER trg_promotion_post_checkout_outbox ON "order".accepted_promotion_intents;
        DROP FUNCTION "order".guard_promotion_post_checkout_outbox();
        """);
}
