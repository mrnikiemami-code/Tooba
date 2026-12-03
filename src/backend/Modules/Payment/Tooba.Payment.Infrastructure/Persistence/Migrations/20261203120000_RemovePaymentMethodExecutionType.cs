using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Payment.Infrastructure.Persistence;

namespace Tooba.Payment.Infrastructure.Persistence.Migrations;

/// <summary>Retires the redundant reference classification, preserving all method and transaction identities.</summary>
[DbContext(typeof(PaymentDbContext))]
[Migration("20261203120000_RemovePaymentMethodExecutionType")]
public sealed class RemovePaymentMethodExecutionType : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Hold the table lock from validation through DROP; no concurrent mismatch can slip through.
        // Do not silently activate a previously rejected built-in code/type combination.
        migrationBuilder.Sql(
            """
            LOCK TABLE payment.payment_methods IN ACCESS EXCLUSIVE MODE;
            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM payment.payment_methods
                    WHERE (code = 'gateway' AND method_type IS DISTINCT FROM 'Gateway')
                       OR (code = 'manual' AND method_type IS DISTINCT FROM 'Manual')
                       OR (code = 'wallet' AND method_type IS DISTINCT FROM 'Wallet')
                ) THEN
                    RAISE EXCEPTION 'payment.method.execution_type_mismatch: inspect before migration';
                END IF;
            END
            $$;
            """);

        migrationBuilder.DropColumn(name: "method_type", schema: "payment", table: "payment_methods");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Custom classifications cannot be reconstructed honestly. Restore the verified pre-migration
        // backup and matching application build for rollback instead of guessing historical values.
        throw new NotSupportedException("Restore the verified pre-migration backup and matching application build.");
    }
}


