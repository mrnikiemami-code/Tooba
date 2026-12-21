using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Catalog.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Catalog.Infrastructure.Persistence.Migrations;

/// <summary>S11.08 — immutable versioned bundle composition owned by Catalog.</summary>
[DbContext(typeof(CatalogDbContext))]
[Migration("20261221130000_AddCatalogBundleComposition")]
public partial class AddCatalogBundleComposition : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            CREATE TABLE IF NOT EXISTS catalog.bundle_revisions (
                bundle_id uuid NOT NULL,
                bundle_revision bigint NOT NULL,
                composition_mode character varying(32) NOT NULL,
                seller_party_id uuid NOT NULL,
                currency character varying(8) NOT NULL,
                composition_fingerprint character varying(128) NOT NULL,
                created_at timestamp with time zone NOT NULL,
                CONSTRAINT pk_bundle_revisions PRIMARY KEY (bundle_id, bundle_revision)
            );

            CREATE TABLE IF NOT EXISTS catalog.bundle_components (
                component_id uuid NOT NULL,
                bundle_id uuid NOT NULL,
                bundle_revision bigint NOT NULL,
                offer_id uuid NOT NULL,
                quantity numeric(18,6) NOT NULL,
                seller_party_id uuid NOT NULL,
                sort_order integer NOT NULL,
                CONSTRAINT pk_bundle_components PRIMARY KEY (component_id),
                CONSTRAINT fk_bundle_components_revision FOREIGN KEY (bundle_id, bundle_revision)
                    REFERENCES catalog.bundle_revisions (bundle_id, bundle_revision) ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ix_bundle_components_offer
                ON catalog.bundle_components (bundle_id, bundle_revision, offer_id);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP TABLE IF EXISTS catalog.bundle_components;
            DROP TABLE IF EXISTS catalog.bundle_revisions;
            """);
    }
}
