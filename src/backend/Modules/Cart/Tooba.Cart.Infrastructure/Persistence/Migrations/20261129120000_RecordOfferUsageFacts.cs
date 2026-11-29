using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Cart.Infrastructure.Persistence;

namespace Tooba.Cart.Infrastructure.Persistence.Migrations;

/// <summary>Cart-owned append-only positive evidence, independent of cart retention.</summary>
[DbContext(typeof(CartDbContext))]
[Migration("20261129120000_RecordOfferUsageFacts")]
public sealed class RecordOfferUsageFacts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Schema-owned SQL artifact: intentionally no EF tracked entity or relationship.
        // The trigger and line write commit/roll back in the same Cart transaction,
        // including merge, expiry, cascade deletion and non-EF Cart writers.
        migrationBuilder.Sql("""
            CREATE TABLE cart.offer_usage_facts (
                offer_id uuid PRIMARY KEY,
                first_observed_at timestamp with time zone NOT NULL DEFAULT clock_timestamp()
            );
            CREATE FUNCTION cart.record_offer_usage_fact() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP IN ('DELETE', 'UPDATE') THEN
                    INSERT INTO cart.offer_usage_facts (offer_id) VALUES (OLD.offer_id)
                    ON CONFLICT (offer_id) DO NOTHING;
                END IF;
                IF TG_OP IN ('INSERT', 'UPDATE') THEN
                    INSERT INTO cart.offer_usage_facts (offer_id) VALUES (NEW.offer_id)
                    ON CONFLICT (offer_id) DO NOTHING;
                END IF;
                RETURN NULL;
            END;
            $$;
            CREATE TRIGGER record_offer_usage_fact
                AFTER INSERT OR UPDATE OF offer_id OR DELETE ON cart.cart_lines
                FOR EACH ROW EXECUTE FUNCTION cart.record_offer_usage_fact();
            CREATE INDEX ix_cart_lines_offer_id ON cart.cart_lines (offer_id);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Offer usage evidence must not be destroyed by a downgrade. Restore a verified database backup instead.");
}
