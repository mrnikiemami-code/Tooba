using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Offer.Infrastructure.Persistence;

namespace Tooba.Offer.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Forward-only coverage activation: an Offer created after this migration starts at coverage_epoch 1
    /// because every participant writer integrated in this change admits its reference first. Existing Offer
    /// identities keep epoch 0 and remain ineligible; no row is reclassified and no historical absence is inferred.
    /// </summary>
    [DbContext(typeof(OfferDbContext))]
    [Migration("20261129140000_ActivateNewOfferDeletionCoverage")]
    public sealed class ActivateNewOfferDeletionCoverage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION offer.register_reference_fence() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    INSERT INTO offer.reference_fences (offer_id, seller_party_id, catalog_variant_id, coverage_epoch)
                    VALUES (NEW.offer_id, NEW.seller_party_id, NEW.catalog_variant_id, 1)
                    ON CONFLICT (offer_id) DO NOTHING;
                    IF EXISTS (
                        SELECT 1 FROM offer.reference_fences AS fence
                        WHERE fence.offer_id = NEW.offer_id
                            AND (fence.deleted_at IS NOT NULL OR fence.seller_party_id <> NEW.seller_party_id
                                OR fence.catalog_variant_id <> NEW.catalog_variant_id)
                    ) THEN
                        RAISE EXCEPTION 'offer identity already retired or assigned'
                            USING ERRCODE = '23505', CONSTRAINT = 'offer_deleted_identity';
                    END IF;
                    RETURN NEW;
                END;
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Coverage activation is forward-only; restore a verified database backup instead.");
    }
}
