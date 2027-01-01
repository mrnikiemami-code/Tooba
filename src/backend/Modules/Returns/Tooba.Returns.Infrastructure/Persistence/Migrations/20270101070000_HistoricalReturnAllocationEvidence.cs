using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Returns.Infrastructure.Persistence.Migrations;

/// <summary>Returns-owned original paid allocation claim, additive and immutable; legacy rows stay null.</summary>
public partial class HistoricalReturnAllocationEvidence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "historical_allocation_evidence",
            schema: "returns",
            table: "return_requests",
            type: "text",
            nullable: true);

        migrationBuilder.Sql("""
            CREATE FUNCTION returns.guard_historical_return_allocation() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE' THEN
                    IF OLD.historical_allocation_evidence IS NOT NULL THEN
                        RAISE EXCEPTION 'immutable historical return allocation';
                    END IF;
                    RETURN OLD;
                END IF;
                IF OLD.historical_allocation_evidence IS DISTINCT FROM NEW.historical_allocation_evidence
                   OR (OLD.historical_allocation_evidence IS NOT NULL AND
                       (OLD.refund_amount IS DISTINCT FROM NEW.refund_amount OR
                        OLD.checkout_id IS DISTINCT FROM NEW.checkout_id OR
                        OLD.seller_order_id IS DISTINCT FROM NEW.seller_order_id OR
                        OLD.currency IS DISTINCT FROM NEW.currency))
                THEN
                    RAISE EXCEPTION 'immutable historical return allocation';
                END IF;
                RETURN NEW;
            END; $$;
            CREATE TRIGGER trg_historical_return_allocation_immutable
            BEFORE UPDATE OR DELETE ON returns.return_requests FOR EACH ROW
            EXECUTE FUNCTION returns.guard_historical_return_allocation();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM returns.return_requests WHERE historical_allocation_evidence IS NOT NULL)
                THEN RAISE EXCEPTION 'historical return allocations exist; refusing destructive rollback'; END IF;
            END $$;
            DROP TRIGGER trg_historical_return_allocation_immutable ON returns.return_requests;
            DROP FUNCTION returns.guard_historical_return_allocation();
            """);
        migrationBuilder.DropColumn(name: "historical_allocation_evidence", schema: "returns", table: "return_requests");
    }
}
