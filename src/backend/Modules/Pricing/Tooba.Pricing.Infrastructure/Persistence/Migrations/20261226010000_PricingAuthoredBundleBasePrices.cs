using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Pricing.Infrastructure.Persistence.Migrations;

/// <summary>Adds typed independently authored bundle prices without modifying Offer price rows.</summary>
[DbContext(typeof(PricingDbContext))]
[Migration("20261226010000_PricingAuthoredBundleBasePrices")]
public sealed class PricingAuthoredBundleBasePrices : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "bundle_prices", schema: "pricing",
            columns: table => new
            {
                price_id = table.Column<Guid>(type: "uuid", nullable: false),
                bundle_id = table.Column<Guid>(type: "uuid", nullable: false),
                bundle_revision = table.Column<long>(type: "bigint", nullable: false),
                seller_party_id = table.Column<Guid>(type: "uuid", nullable: false),
                composition_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                market = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                currency_scale = table.Column<int>(type: "integer", nullable: false),
                amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                valid_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                retired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                retired_by = table.Column<Guid>(type: "uuid", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_bundle_prices", x => x.price_id);
                table.CheckConstraint("ck_bundle_prices_shape", "bundle_revision >= 1 AND price_id <> '00000000-0000-0000-0000-000000000000'::uuid AND bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid AND seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid AND actor_user_id <> '00000000-0000-0000-0000-000000000000'::uuid AND amount >= 0 AND currency_scale BETWEEN 0 AND 4 AND trunc(amount, currency_scale) = amount AND composition_fingerprint ~ '^[0-9a-f]{64}$' AND currency ~ '^[A-Z]{3}$' AND (valid_to IS NULL OR valid_to > valid_from) AND ((retired_at IS NULL AND retired_by IS NULL) OR (retired_at IS NOT NULL AND retired_by IS NOT NULL))");
            });
        migrationBuilder.CreateIndex(name: "ix_bundle_prices_exact_scope", schema: "pricing", table: "bundle_prices",
            columns: new[] { "bundle_id", "bundle_revision", "seller_party_id", "market", "channel", "currency", "valid_from" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM pricing.bundle_prices) THEN RAISE EXCEPTION 'Cannot discard authored bundle prices'; END IF; END $$;");
        migrationBuilder.DropTable(name: "bundle_prices", schema: "pricing");
    }
}
