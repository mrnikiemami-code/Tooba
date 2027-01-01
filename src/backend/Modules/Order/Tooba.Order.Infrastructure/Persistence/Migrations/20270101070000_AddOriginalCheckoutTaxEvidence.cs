using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Order.Infrastructure.Persistence.Migrations;

/// <summary>Store the actual complete original Tax-owner evidence in the immutable H2 row.
/// Existing history without this evidence is not backfilled or declared tax verified.</summary>
[DbContext(typeof(OrderDbContext))]
[Migration("20270101070000_AddOriginalCheckoutTaxEvidence")]
public sealed class AddOriginalCheckoutTaxEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "order".historical_financial_snapshots
            ADD COLUMN tax_evidence_payload text NULL,
            ADD COLUMN tax_evidence_payload_fingerprint character varying(64) NULL,
            ADD COLUMN tax_owner_evidence_fingerprint character varying(64) NULL,
            ADD CONSTRAINT ck_order_original_checkout_tax_evidence CHECK (
                (tax_evidence_payload IS NULL AND tax_evidence_payload_fingerprint IS NULL AND tax_owner_evidence_fingerprint IS NULL)
                OR (tax_evidence_payload IS NOT NULL AND octet_length(tax_evidence_payload) > 0
                    AND tax_evidence_payload_fingerprint IS NOT NULL AND tax_evidence_payload_fingerprint ~ '^[0-9a-f]{64}$'
                    AND tax_owner_evidence_fingerprint IS NOT NULL AND tax_owner_evidence_fingerprint ~ '^[0-9a-f]{64}$')
            );
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("order.promotion.recovery_schema_forward_only");
}
