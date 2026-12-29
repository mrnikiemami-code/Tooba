using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Allow an operation receipt's transaction-local claim exactly once, without
/// ever allowing a pending receipt or a modification of finalized evidence to commit.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261229125000_PromotionAtomicReceiptFinalization")]
public sealed class PromotionAtomicReceiptFinalization : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE promotion.promotion_operation_receipts IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.promotion_operation_receipts WHERE result_code = 'pending')
            THEN RAISE EXCEPTION 'Existing pending receipt requires owner reconciliation' USING ERRCODE = '23514';
            END IF;
        END $$;
        ALTER TABLE promotion.promotion_operation_receipts ADD CONSTRAINT ck_por_pending_shape
            CHECK (result_code <> 'pending' OR (claim_id IS NULL AND result_version IS NULL AND receipt_schema = 1 AND result_payload = '{}'));
        DROP TRIGGER trg_economic_immutable ON promotion.promotion_operation_receipts;

        CREATE FUNCTION promotion.fn_economic_receipt_finalize() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP = 'DELETE' THEN
                RAISE EXCEPTION 'Economic operation receipt cannot be deleted' USING ERRCODE = '23514';
            END IF;
            IF OLD.result_code <> 'pending' OR NEW.result_code = 'pending'
                OR NEW.trusted_namespace IS DISTINCT FROM OLD.trusted_namespace
                OR NEW.principal_scope IS DISTINCT FROM OLD.principal_scope
                OR NEW.operation_id IS DISTINCT FROM OLD.operation_id
                OR NEW.kind IS DISTINCT FROM OLD.kind
                OR NEW.intent_hash IS DISTINCT FROM OLD.intent_hash
                OR NEW.receipt_schema IS DISTINCT FROM OLD.receipt_schema
                OR NEW.committed_at < OLD.committed_at
            THEN RAISE EXCEPTION 'Economic finalized receipt or operation identity is immutable' USING ERRCODE = '23514';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER trg_economic_receipt_finalize BEFORE UPDATE OR DELETE ON promotion.promotion_operation_receipts
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_receipt_finalize();

        CREATE FUNCTION promotion.fn_economic_receipt_no_pending() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            -- Deferred trigger sees the final row, not the queued INSERT's intermediate NEW values.
            IF EXISTS (SELECT 1 FROM promotion.promotion_operation_receipts r
                WHERE r.trusted_namespace = NEW.trusted_namespace AND r.principal_scope = NEW.principal_scope
                  AND r.operation_id = NEW.operation_id AND r.result_code = 'pending')
            THEN RAISE EXCEPTION 'Pending economic operation receipt cannot commit' USING ERRCODE = '23514';
            END IF;
            RETURN NULL;
        END $$;
        CREATE CONSTRAINT TRIGGER trg_economic_receipt_no_pending AFTER INSERT OR UPDATE ON promotion.promotion_operation_receipts
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_receipt_no_pending();
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE promotion.promotion_operation_receipts IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM promotion.promotion_operation_receipts)
            THEN RAISE EXCEPTION 'Cannot downgrade receipt protocol with economic evidence' USING ERRCODE = '23514';
            END IF;
        END $$;
        DROP TRIGGER trg_economic_receipt_no_pending ON promotion.promotion_operation_receipts;
        DROP FUNCTION promotion.fn_economic_receipt_no_pending();
        DROP TRIGGER trg_economic_receipt_finalize ON promotion.promotion_operation_receipts;
        DROP FUNCTION promotion.fn_economic_receipt_finalize();
        ALTER TABLE promotion.promotion_operation_receipts DROP CONSTRAINT ck_por_pending_shape;
        CREATE TRIGGER trg_economic_immutable BEFORE UPDATE OR DELETE ON promotion.promotion_operation_receipts
            FOR EACH ROW EXECUTE FUNCTION promotion.fn_economic_immutable();
        """);
}
