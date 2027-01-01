using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Cart.Infrastructure.Persistence.Migrations;

/// <summary>Original V2 conversion effect. No legacy backfill or downgrade that discards history.</summary>
[DbContext(typeof(CartDbContext))]
[Migration("20270101040000_AddPromotionCheckoutConversions")]
public sealed class AddPromotionCheckoutConversions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE cart.promotion_checkout_conversions (
                operation_id uuid CONSTRAINT pk_promotion_checkout_conversions PRIMARY KEY,
                checkout_id uuid NOT NULL,
                cart_id uuid NOT NULL CONSTRAINT fk_promotion_checkout_conversion_cart
                    REFERENCES cart.carts(cart_id) ON DELETE RESTRICT,
                actor_user_id uuid NOT NULL,
                store_id uuid NOT NULL,
                original_version integer NOT NULL,
                converted_version integer NOT NULL,
                original_capture_fingerprint varchar(64) NOT NULL,
                request_fingerprint varchar(64) NOT NULL,
                converted_at timestamptz NOT NULL,
                CONSTRAINT ck_promotion_checkout_conversion_version
                    CHECK (original_version > 0 AND converted_version > original_version)
            );
            CREATE UNIQUE INDEX ix_promotion_checkout_conversions_cart_id
                ON cart.promotion_checkout_conversions(cart_id);
            CREATE UNIQUE INDEX ix_promotion_checkout_conversions_checkout_id
                ON cart.promotion_checkout_conversions(checkout_id);
            CREATE FUNCTION cart.reject_promotion_checkout_conversion_change()
                RETURNS trigger LANGUAGE plpgsql AS $guard$
                BEGIN
                    RAISE EXCEPTION 'cart promotion checkout conversion history is immutable';
                END;
                $guard$;
            CREATE TRIGGER promotion_checkout_conversion_immutable
                BEFORE UPDATE OR DELETE OR TRUNCATE ON cart.promotion_checkout_conversions
                FOR EACH STATEMENT EXECUTE FUNCTION cart.reject_promotion_checkout_conversion_change();
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Original Cart conversion history must not be dropped.");
}
