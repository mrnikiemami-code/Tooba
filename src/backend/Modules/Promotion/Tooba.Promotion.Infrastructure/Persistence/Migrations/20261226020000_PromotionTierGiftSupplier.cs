using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Captures the resolved supplier on each new immutable tier gift row.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261226020000_PromotionTierGiftSupplier")]
public sealed class PromotionTierGiftSupplier : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Existing historical rows remain untouched with NULL supplier; PostgreSQL enforces the
        // constraint for every new insertion or update without rewriting old revisions.
        migrationBuilder.Sql("""
            ALTER TABLE promotion.campaign_benefit_tier_gifts
                ADD COLUMN supplier_party_id uuid NULL;
            ALTER TABLE promotion.campaign_benefit_tier_gifts
                ADD CONSTRAINT ck_tier_gifts_supplier
                CHECK (supplier_party_id IS NULL OR supplier_party_id <> '00000000-0000-0000-0000-000000000000'::uuid) NOT VALID;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Never erase the frozen supplier provenance of a newer tier gift revision.
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM promotion.campaign_benefit_tier_gifts WHERE supplier_party_id IS NOT NULL) THEN
                    RAISE EXCEPTION 'cannot drop frozen tier gift supplier provenance';
                END IF;
            END $$;
            ALTER TABLE promotion.campaign_benefit_tier_gifts DROP CONSTRAINT ck_tier_gifts_supplier;
            ALTER TABLE promotion.campaign_benefit_tier_gifts DROP COLUMN supplier_party_id;
            """);
    }
}
