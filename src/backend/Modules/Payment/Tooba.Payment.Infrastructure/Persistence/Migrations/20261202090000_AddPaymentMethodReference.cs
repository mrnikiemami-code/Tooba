using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Payment.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Payment.Infrastructure.Persistence.Migrations;

/// <summary>
/// Central payment-method reference and the three stable method identities already used by the
/// gateway/manual/wallet execution paths. No provider mapping is changed.
/// </summary>
[DbContext(typeof(PaymentDbContext))]
[Migration("20261202090000_AddPaymentMethodReference")]
public partial class AddPaymentMethodReference : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "payment_methods",
            schema: "payment",
            columns: table => new
            {
                payment_method_id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                accounting_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                method_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table => table.PrimaryKey("pk_payment_methods", x => x.payment_method_id));

        migrationBuilder.CreateTable(
            name: "payment_method_translations",
            schema: "payment",
            columns: table => new
            {
                translation_id = table.Column<Guid>(type: "uuid", nullable: false),
                payment_method_id = table.Column<Guid>(type: "uuid", nullable: false),
                language_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payment_method_translations", x => x.translation_id);
                table.ForeignKey(
                    name: "fk_payment_method_translations_payment_methods_payment_method_id",
                    column: x => x.payment_method_id,
                    principalSchema: "payment",
                    principalTable: "payment_methods",
                    principalColumn: "payment_method_id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_payment_methods_code",
            schema: "payment",
            table: "payment_methods",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_payment_methods_is_active_sort_order",
            schema: "payment",
            table: "payment_methods",
            columns: new[] { "is_active", "sort_order" });

        migrationBuilder.CreateIndex(
            name: "ix_payment_method_translations_payment_method_id_language_id",
            schema: "payment",
            table: "payment_method_translations",
            columns: new[] { "payment_method_id", "language_id" },
            unique: true);

        migrationBuilder.Sql(
            """
            INSERT INTO payment.payment_methods
                (payment_method_id, code, name, accounting_code, method_type, is_active, sort_order, created_at, updated_at)
            VALUES
                ('01900000-0000-7000-8000-000000000001', 'gateway', 'درگاه بانکی', NULL, 'Gateway', true, 10, '2026-12-02T00:00:00+00:00', '2026-12-02T00:00:00+00:00'),
                ('01900000-0000-7000-8000-000000000002', 'manual', 'کارت به کارت', NULL, 'Manual', true, 20, '2026-12-02T00:00:00+00:00', '2026-12-02T00:00:00+00:00'),
                ('01900000-0000-7000-8000-000000000003', 'wallet', 'کیف پول', NULL, 'Wallet', true, 30, '2026-12-02T00:00:00+00:00', '2026-12-02T00:00:00+00:00')
            ON CONFLICT (code) DO NOTHING;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "payment_method_translations", schema: "payment");
        migrationBuilder.DropTable(name: "payment_methods", schema: "payment");
    }
}





