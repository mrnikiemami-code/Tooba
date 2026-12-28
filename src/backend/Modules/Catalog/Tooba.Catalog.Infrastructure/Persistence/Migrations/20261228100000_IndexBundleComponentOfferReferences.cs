using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Catalog.Infrastructure.Persistence.Migrations;

/// <summary>Indexes immutable bundle references by Offer for the owner-authorized deletion guard.</summary>
[DbContext(typeof(CatalogDbContext))]
[Migration("20261228100000_IndexBundleComponentOfferReferences")]
public sealed class IndexBundleComponentOfferReferences : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            CREATE INDEX IF NOT EXISTS ix_bundle_components_offer_identity
                ON catalog.bundle_components (offer_id);
            """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP INDEX IF EXISTS catalog.ix_bundle_components_offer_identity;");
}
