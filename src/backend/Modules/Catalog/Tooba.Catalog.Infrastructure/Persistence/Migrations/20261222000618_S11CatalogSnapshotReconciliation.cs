using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Catalog.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Forward-only model/snapshot reconciliation for Catalog. The existing raw-SQL/legacy
    /// migrations already created these tables/columns without Designer snapshots; this
    /// migration records durable ownership by asserting the invariant instead of duplicating
    /// any CREATE/DROP against the applied DEV schema.
    /// </summary>
    public partial class S11CatalogSnapshotReconciliation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $$
                DECLARE
                    missing text := '';
                    required_table text;
                    t text;
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1 FROM information_schema.columns
                        WHERE table_schema = 'catalog' AND table_name = 'products'
                          AND column_name = 'quantity_decimal_places')
                    THEN missing := missing || ',catalog.products.quantity_decimal_places'; END IF;
                    IF NOT EXISTS (
                        SELECT 1 FROM information_schema.columns
                        WHERE table_schema = 'catalog' AND table_name = 'products'
                          AND column_name = 'quantity_step')
                    THEN missing := missing || ',catalog.products.quantity_step'; END IF;
                    IF NOT EXISTS (
                        SELECT 1 FROM information_schema.columns
                        WHERE table_schema = 'catalog' AND table_name = 'products'
                          AND column_name = 'unit_of_measure_id')
                    THEN missing := missing || ',catalog.products.unit_of_measure_id'; END IF;
                    FOREACH required_table IN ARRAY ARRAY[
                        'products','variants','categories','brands','tags','unit_of_measure_translations','units_of_measure',
                        'mega_menu_items','mega_menu_item_translations',
                        'reservation_cycle_policy_overrides','reservation_policy_audit_events',
                        'store_appearance_settings','store_checkout_abuse_settings','store_checkout_identity_settings',
                        'store_hold_policy_settings','store_landing_page_sections','store_landing_pages',
                        'store_menu_items','store_menus','store_quantity_settings','store_templates',
                        'template_attribute_definitions','template_attribute_options','template_brands',
                        'template_categories','template_category_attribute_bindings','template_category_facet_configurations',
                        'template_category_slug_histories','template_category_tag_assignments','template_category_translations',
                        'template_localized_texts','template_mega_menu_item_translations','template_mega_menu_items',
                        'template_product_attribute_values','template_product_categories','template_product_history_entries',
                        'template_product_media_references','template_product_tag_assignments','template_product_variant_axes',
                        'template_products','template_store_landing_page_sections','template_store_landing_pages',
                        'template_tags','template_variant_attribute_values','template_variants'
                    ]
                    LOOP
                        IF to_regclass('catalog.' || required_table) IS NULL THEN
                            missing := missing || ',catalog.' || required_table;
                        END IF;
                    END LOOP;
                    IF missing <> '' THEN
                        RAISE EXCEPTION 'Catalog model reconciliation invariant failed; missing objects: %', missing;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SELECT 1;");
        }
    }
}
