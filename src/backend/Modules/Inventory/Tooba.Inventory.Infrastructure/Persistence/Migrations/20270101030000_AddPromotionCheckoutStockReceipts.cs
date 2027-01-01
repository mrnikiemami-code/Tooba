using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Inventory.Infrastructure.Persistence.Migrations;

/// <summary>Candidate original V2 stock effect journal; forward-only, no historic backfill.</summary>
[DbContext(typeof(InventoryDbContext))]
[Migration("20270101030000_AddPromotionCheckoutStockReceipts")]
public sealed class AddPromotionCheckoutStockReceipts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE inventory.promotion_checkout_stock_receipts (
                operation_id uuid CONSTRAINT pk_promotion_checkout_stock_receipts PRIMARY KEY,
                checkout_id uuid NOT NULL,
                cart_id uuid NOT NULL,
                actor_user_id uuid NOT NULL,
                scope_fingerprint varchar(128) NOT NULL,
                request_fingerprint varchar(64) NOT NULL,
                receipt_fingerprint varchar(64) NOT NULL,
                hold_count integer NOT NULL,
                recorded_at timestamptz NOT NULL,
                CONSTRAINT ck_promotion_checkout_stock_receipts_count CHECK (hold_count > 0)
            );
            CREATE UNIQUE INDEX ix_promotion_checkout_stock_receipts_checkout_id ON inventory.promotion_checkout_stock_receipts(checkout_id);
            CREATE UNIQUE INDEX ix_promotion_checkout_stock_receipts_cart_id ON inventory.promotion_checkout_stock_receipts(cart_id);
            CREATE TABLE inventory.promotion_checkout_stock_holds (
                reservation_id uuid CONSTRAINT pk_promotion_checkout_stock_holds PRIMARY KEY
                    CONSTRAINT fk_promotion_stock_hold_reservation REFERENCES inventory.reservations(reservation_id) ON DELETE RESTRICT,
                operation_id uuid NOT NULL CONSTRAINT fk_promotion_stock_hold_receipt
                    REFERENCES inventory.promotion_checkout_stock_receipts(operation_id) ON DELETE RESTRICT,
                order_line_id uuid NOT NULL,
                component_id uuid NULL,
                seller_party_id uuid NOT NULL,
                offer_id uuid NOT NULL,
                variant_id uuid NOT NULL,
                unit_of_measure_id uuid NOT NULL,
                quantity numeric(18,6) NOT NULL,
                stock_item_id uuid NOT NULL CONSTRAINT fk_promotion_stock_hold_position
                    REFERENCES inventory.stock_positions(stock_item_id) ON DELETE RESTRICT,
                reused boolean NOT NULL,
                CONSTRAINT ck_promotion_checkout_stock_holds_quantity CHECK (quantity > 0)
            );
            CREATE INDEX ix_promotion_checkout_stock_holds_operation_id
                ON inventory.promotion_checkout_stock_holds(operation_id);
            CREATE INDEX ix_promotion_checkout_stock_holds_stock_item_id
                ON inventory.promotion_checkout_stock_holds(stock_item_id);
            CREATE FUNCTION inventory.reject_promotion_checkout_stock_history_change()
                RETURNS trigger LANGUAGE plpgsql AS $guard$
                BEGIN
                    RAISE EXCEPTION 'promotion checkout stock history is immutable';
                END;
                $guard$;
            CREATE TRIGGER promotion_checkout_stock_receipts_immutable
                BEFORE UPDATE OR DELETE OR TRUNCATE ON inventory.promotion_checkout_stock_receipts
                FOR EACH STATEMENT EXECUTE FUNCTION inventory.reject_promotion_checkout_stock_history_change();
            CREATE TRIGGER promotion_checkout_stock_holds_immutable
                BEFORE UPDATE OR DELETE OR TRUNCATE ON inventory.promotion_checkout_stock_holds
                FOR EACH STATEMENT EXECUTE FUNCTION inventory.reject_promotion_checkout_stock_history_change();
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Original checkout stock effects must not be dropped.");
}
