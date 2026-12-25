using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Records the authoritative scale alongside each new immutable gift commitment.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261225235900_PromotionGiftCommitmentCurrencyScale")]
public sealed class PromotionGiftCommitmentCurrencyScale : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Keep historical rows byte-for-byte unchanged; the old writer used a known 0/2 scale.
        // NOT VALID preserves those existing rows while PostgreSQL enforces the constraint for
        // every new insertion. Existing commitment immutability triggers remain enabled.
        migrationBuilder.Sql("""
            ALTER TABLE promotion.campaign_gift_commitments
                ADD COLUMN currency_decimal_places integer NULL;
            ALTER TABLE promotion.campaign_gift_commitments
                ADD CONSTRAINT ck_gift_commitments_currency_scale
                CHECK (currency_decimal_places IS NOT NULL AND currency_decimal_places BETWEEN 0 AND 4) NOT VALID;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Never erase the precision of a newer frozen financial obligation.
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM promotion.campaign_gift_commitments WHERE currency_decimal_places IS NOT NULL) THEN
                    RAISE EXCEPTION 'cannot drop frozen gift currency precision';
                END IF;
            END $$;
            ALTER TABLE promotion.campaign_gift_commitments DROP CONSTRAINT ck_gift_commitments_currency_scale;
            ALTER TABLE promotion.campaign_gift_commitments DROP COLUMN currency_decimal_places;
            """);
    }
}
