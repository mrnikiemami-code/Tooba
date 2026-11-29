using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Offer.Infrastructure.Persistence;

namespace Tooba.Offer.Infrastructure.Persistence.Migrations;

/// <summary>Activate forward-only epoch 2 after owner-local admission is installed in the same release.
/// The deployment must stop older binaries before applying this migration. No historical upgrade.</summary>
[DbContext(typeof(OfferDbContext))]
[Migration("20261129160000_ActivateGuardedReferenceAdmission")]
public sealed class ActivateGuardedReferenceAdmission : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            -- Reject an unexpected physical direct Offer reference before activating the new epoch.
            -- PostgreSQL catalog metadata only; no foreign owner data is queried or mutated.
            DO $gate$
            DECLARE unexpected text;
            BEGIN
                SELECT string_agg(c.table_schema || '.' || c.table_name || '.' || c.column_name, ', ')
                INTO unexpected FROM information_schema.columns c
                WHERE c.table_schema NOT IN ('pg_catalog','information_schema')
                  AND c.column_name ~ '(^|_)offer_ids?
            LANGUAGE plpgsql AS $$
            BEGIN
                INSERT INTO offer.reference_fences (offer_id, seller_party_id, catalog_variant_id, coverage_epoch)
                VALUES (NEW.offer_id, NEW.seller_party_id, NEW.catalog_variant_id, 2)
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

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Do not restore an uncertified deletion epoch.");
}

                  AND (c.table_schema,c.table_name,c.column_name) NOT IN (
                    ('cart','cart_lines','offer_id'), ('cart','offer_usage_facts','offer_id'),
                    ('order','order_lines','offer_id'), ('pricing','prices','offer_id'),
                    ('pricing','offer_price_changes','offer_id'), ('inventory','stock_positions','offer_id'),
                    ('inventory','offer_allocations','offer_id'), ('inventory','offer_inventory_changes','offer_id'),
                    ('promotion','promotions','offer_id'), ('promotion','merchandising_campaign_offers','seller_offer_id'),
                    ('tax','offer_classifications','offer_id'), ('offer','offers','offer_id'),
                    ('offer','offer_history','offer_id'), ('offer','offer_shipping_methods','offer_id'),
                    ('offer','reference_fences','offer_id'));
                IF unexpected IS NOT NULL THEN RAISE EXCEPTION 'Unclassified Offer reference fields: %', unexpected; END IF;
            END;
            $gate$;
            CREATE OR REPLACE FUNCTION offer.register_reference_fence() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                INSERT INTO offer.reference_fences (offer_id, seller_party_id, catalog_variant_id, coverage_epoch)
                VALUES (NEW.offer_id, NEW.seller_party_id, NEW.catalog_variant_id, 2)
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

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Do not restore an uncertified deletion epoch.");
}
