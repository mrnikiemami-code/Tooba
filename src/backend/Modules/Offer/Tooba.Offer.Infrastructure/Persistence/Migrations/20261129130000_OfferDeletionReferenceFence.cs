using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Offer.Infrastructure.Persistence;

namespace Tooba.Offer.Infrastructure.Persistence.Migrations;

/// <summary>Offer-owned atomic reference fence and deletion receipt. Coverage stays unknown until every participant is integrated and verified.</summary>
[DbContext(typeof(OfferDbContext))]
[Migration("20261129130000_OfferDeletionReferenceFence")]
public sealed class OfferDeletionReferenceFence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // SQL-owned persistence invariant, not an EF entity or cross-schema relationship.
        migrationBuilder.Sql("""
            CREATE TABLE offer.reference_fences (
                offer_id uuid PRIMARY KEY,
                seller_party_id uuid NOT NULL,
                catalog_variant_id uuid NOT NULL,
                coverage_epoch integer NOT NULL DEFAULT 0 CHECK (coverage_epoch >= 0),
                protected_at timestamptz NULL,
                deleted_at timestamptz NULL,
                deleted_revision timestamptz NULL,
                deletion_operation_id uuid NULL,
                deletion_actor_user_id uuid NULL,
                CHECK ((deleted_at IS NULL AND deleted_revision IS NULL AND deletion_operation_id IS NULL AND deletion_actor_user_id IS NULL)
                    OR (deleted_at IS NOT NULL AND deleted_revision IS NOT NULL AND deletion_operation_id IS NOT NULL AND deletion_actor_user_id IS NOT NULL))
            );
            -- Existing identity is known. Historical absence is not: coverage remains zero.
            INSERT INTO offer.reference_fences (offer_id, seller_party_id, catalog_variant_id)
                SELECT offer_id, seller_party_id, catalog_variant_id FROM offer.offers;

            CREATE FUNCTION offer.register_reference_fence() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                INSERT INTO offer.reference_fences (offer_id, seller_party_id, catalog_variant_id)
                VALUES (NEW.offer_id, NEW.seller_party_id, NEW.catalog_variant_id)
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
            CREATE TRIGGER register_reference_fence BEFORE INSERT ON offer.offers
                FOR EACH ROW EXECUTE FUNCTION offer.register_reference_fence();

            CREATE FUNCTION offer.try_delete_unused_offer(
                target_id uuid, expected_seller uuid, expected_revision timestamptz,
                operation_id uuid, actor_id uuid, occurred_at timestamptz)
            RETURNS text LANGUAGE plpgsql AS $$
            DECLARE
                fence offer.reference_fences%ROWTYPE;
                removed_count integer;
            BEGIN
                IF target_id IS NULL OR expected_seller IS NULL OR expected_revision IS NULL
                    OR operation_id IS NULL OR actor_id IS NULL OR occurred_at IS NULL
                    OR target_id = '00000000-0000-0000-0000-000000000000'
                    OR expected_seller = '00000000-0000-0000-0000-000000000000'
                    OR operation_id = '00000000-0000-0000-0000-000000000000'
                    OR actor_id = '00000000-0000-0000-0000-000000000000' THEN
                    RETURN 'conflict';
                END IF;
                SELECT * INTO fence FROM offer.reference_fences WHERE offer_id = target_id FOR UPDATE;
                IF NOT FOUND OR fence.seller_party_id <> expected_seller THEN RETURN 'not_found'; END IF;
                IF fence.deleted_at IS NOT NULL THEN
                    IF fence.deletion_operation_id = operation_id AND fence.deletion_actor_user_id = actor_id
                        AND fence.deleted_revision = expected_revision THEN
                        RETURN 'replayed';
                    END IF;
                    RETURN 'conflict';
                END IF;
                IF fence.protected_at IS NOT NULL THEN RETURN 'protected'; END IF;
                -- Release requires a certified participant-coverage epoch. No application
                -- writer in this change sets that epoch, including new offers.
                IF fence.coverage_epoch <> 1 THEN RETURN 'unknown'; END IF;
                -- Atomic CAS against simultaneous Offer edits. The FK cascade removes only
                -- Offer-owned shipping-method links; prior append-only history remains.
                DELETE FROM offer.offers WHERE offer_id = target_id
                    AND seller_party_id = expected_seller AND updated_at = expected_revision;
                GET DIAGNOSTICS removed_count = ROW_COUNT;
                IF removed_count <> 1 THEN RETURN 'conflict'; END IF;
                UPDATE offer.reference_fences SET deleted_at = occurred_at,
                    deleted_revision = expected_revision, deletion_operation_id = operation_id,
                    deletion_actor_user_id = actor_id WHERE offer_id = target_id;
                RETURN 'deleted';
            END;
            $$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Deletion identities and receipts must not be destroyed by a downgrade. Restore a verified database backup instead.");
}
