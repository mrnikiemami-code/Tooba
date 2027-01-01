using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Order.Infrastructure.Persistence.Migrations;

/// <summary>Exact original stock request and owner cycle policy; never regenerate after unknown effect.</summary>
[DbContext(typeof(OrderDbContext))]
[Migration("20270101050000_AddPromotionStockPreparations")]
public sealed class AddPromotionStockPreparations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE "order".promotion_stock_preparations (
                operation_id uuid CONSTRAINT pk_promotion_stock_preparations PRIMARY KEY
                    CONSTRAINT fk_promotion_stock_preparation_capture REFERENCES "order".promotion_checkout_captures(operation_id) ON DELETE RESTRICT,
                checkout_id uuid NOT NULL,
                cart_id uuid NOT NULL,
                actor_user_id uuid NOT NULL,
                store_id uuid NOT NULL,
                original_capture_fingerprint varchar(64) NOT NULL,
                payload_fingerprint varchar(64) NOT NULL,
                payload text NOT NULL,
                prepared_at_utc_ticks bigint NOT NULL,
                CONSTRAINT ck_promotion_stock_preparation_ticks CHECK (prepared_at_utc_ticks > 0)
            );
            CREATE UNIQUE INDEX ix_promotion_stock_preparations_checkout_id
                ON "order".promotion_stock_preparations(checkout_id);
            CREATE UNIQUE INDEX ix_promotion_stock_preparations_cart_id
                ON "order".promotion_stock_preparations(cart_id);
            CREATE FUNCTION "order".reject_promotion_stock_preparation_change()
                RETURNS trigger LANGUAGE plpgsql AS $guard$
                BEGIN
                    RAISE EXCEPTION 'original promotion stock preparation is immutable';
                END;
                $guard$;
            CREATE TRIGGER promotion_stock_preparation_immutable
                BEFORE UPDATE OR DELETE OR TRUNCATE ON "order".promotion_stock_preparations
                FOR EACH STATEMENT EXECUTE FUNCTION "order".reject_promotion_stock_preparation_change();
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Original promotion stock preparation history cannot be dropped.");
}
