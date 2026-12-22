using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Offer.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Forward-only model/snapshot reconciliation. The shipping column/table and system xmin
    /// mapping already exist from prior applied migration 20261128120000_AddOfferShippingMethods
    /// and PostgreSQL's system column, so every step is guarded and never duplicates CREATE.
    /// </summary>
    public partial class S11OfferSnapshotReconciliation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE offer.offers
                    ADD COLUMN IF NOT EXISTS shipping_selection_mode character varying(16);
                CREATE TABLE IF NOT EXISTS offer.offer_shipping_methods (
                    offer_id uuid NOT NULL,
                    method_id uuid NOT NULL,
                    CONSTRAINT pk_offer_shipping_methods PRIMARY KEY (offer_id, method_id),
                    CONSTRAINT fk_offer_shipping_methods_offers_offer_id FOREIGN KEY (offer_id)
                        REFERENCES offer.offers (offer_id) ON DELETE CASCADE
                );
                CREATE INDEX IF NOT EXISTS ix_offer_shipping_methods_offer_id
                    ON offer.offer_shipping_methods (offer_id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP INDEX IF EXISTS offer.ix_offer_shipping_methods_offer_id;
                DROP TABLE IF EXISTS offer.offer_shipping_methods;
                ALTER TABLE offer.offers
                    DROP COLUMN IF EXISTS shipping_selection_mode;
                """);
        }
    }
}
