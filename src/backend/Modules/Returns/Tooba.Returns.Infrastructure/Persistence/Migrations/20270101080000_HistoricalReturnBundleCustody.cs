using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Returns.Infrastructure.Persistence.Migrations;

/// <summary>Additive historical whole-package physical component evidence; existing legacy rows remain unchanged.</summary>
public partial class HistoricalReturnBundleCustody : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "historical_bundle_inspection", schema: "returns",
            table: "customer_return_receipt_lines", type: "text", nullable: true);
        migrationBuilder.AddColumn<string>(name: "historical_bundle_inspection", schema: "returns",
            table: "return_item_custody", type: "text", nullable: true);
        migrationBuilder.Sql("""
            CREATE FUNCTION returns.guard_historical_bundle_inspection() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE' THEN
                    IF OLD.historical_bundle_inspection IS NOT NULL THEN
                        RAISE EXCEPTION 'immutable historical component custody';
                    END IF;
                    RETURN OLD;
                END IF;
                IF OLD.historical_bundle_inspection IS DISTINCT FROM NEW.historical_bundle_inspection OR
                    (OLD.historical_bundle_inspection IS NOT NULL AND OLD IS DISTINCT FROM NEW) THEN
                    RAISE EXCEPTION 'immutable historical component custody';
                END IF;
                RETURN NEW;
            END; $$;
            CREATE TRIGGER trg_bundle_receipt_immutable BEFORE UPDATE OR DELETE ON returns.customer_return_receipt_lines
            FOR EACH ROW EXECUTE FUNCTION returns.guard_historical_bundle_inspection();
            CREATE TRIGGER trg_bundle_custody_immutable BEFORE UPDATE OR DELETE ON returns.return_item_custody
            FOR EACH ROW EXECUTE FUNCTION returns.guard_historical_bundle_inspection();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM returns.customer_return_receipt_lines WHERE historical_bundle_inspection IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM returns.return_item_custody WHERE historical_bundle_inspection IS NOT NULL)
                THEN RAISE EXCEPTION 'historical bundle custody exists; refusing destructive rollback'; END IF;
            END $$;
            DROP TRIGGER trg_bundle_receipt_immutable ON returns.customer_return_receipt_lines;
            DROP TRIGGER trg_bundle_custody_immutable ON returns.return_item_custody;
            DROP FUNCTION returns.guard_historical_bundle_inspection();
            """);
        migrationBuilder.DropColumn(name: "historical_bundle_inspection", schema: "returns", table: "customer_return_receipt_lines");
        migrationBuilder.DropColumn(name: "historical_bundle_inspection", schema: "returns", table: "return_item_custody");
    }
}
