using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.CustomerAudience.Infrastructure.Persistence.Migrations;

/// <summary>Additive, hand-authored bulk persistence; execution gated on model parity and both DEV editions.</summary>
[DbContext(typeof(CustomerAudienceDbContext))]
[Migration("20261208080101_AddAudienceBulkOperations")]
public sealed class AddAudienceBulkOperations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "audience_bulk_operations", schema: "customer_audience",
            columns: table => new
            {
                operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                market = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                seller_key = table.Column<Guid>(type: "uuid", nullable: false),
                actor = table.Column<Guid>(type: "uuid", nullable: false),
                action = table.Column<int>(type: "integer", nullable: false),
                reference_id = table.Column<Guid>(type: "uuid", nullable: true),
                target_revision = table.Column<long>(type: "bigint", nullable: true),
                query_fingerprint = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                selection_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                matched_count = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<int>(type: "integer", nullable: false),
                revision = table.Column<long>(type: "bigint", nullable: false),
                prepared_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                changed_count = table.Column<int>(type: "integer", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audience_bulk_operations", x => x.operation_id);
                table.CheckConstraint("ck_audience_bulk_action", "action IN (1, 2, 3, 4) AND ((action = 2 AND reference_id IS NULL AND target_revision IS NULL) OR (action <> 2 AND reference_id IS NOT NULL AND target_revision IS NOT NULL AND target_revision > 0))");
                table.CheckConstraint("ck_audience_bulk_counts", "matched_count > 0 AND (changed_count IS NULL OR (changed_count >= 0 AND changed_count <= matched_count))");
                table.CheckConstraint("ck_audience_bulk_time", "expires_at > prepared_at AND (finished_at IS NULL OR finished_at >= prepared_at)");
                table.CheckConstraint("ck_audience_bulk_lifecycle", "(status = 1 AND revision = 1 AND finished_at IS NULL AND changed_count IS NULL) OR (status = 2 AND revision = 2 AND finished_at IS NOT NULL AND finished_at < expires_at AND changed_count IS NOT NULL) OR (status = 3 AND revision = 2 AND finished_at IS NOT NULL AND finished_at < expires_at AND changed_count IS NULL) OR (status = 4 AND revision = 2 AND finished_at IS NOT NULL AND finished_at >= expires_at AND changed_count IS NULL)");
                table.CheckConstraint("ck_audience_bulk_digest", "length(selection_fingerprint) = 64 AND length(query_fingerprint) > 0");
            });
        migrationBuilder.CreateTable(
            name: "audience_bulk_rows", schema: "customer_audience",
            columns: table => new
            {
                operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                customer_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                expected_revision = table.Column<long>(type: "bigint", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audience_bulk_rows", x => new { x.operation_id, x.customer_user_id });
                table.CheckConstraint("ck_audience_bulk_row_revision", "expected_revision >= 0 AND expected_revision < 9223372036854775807");
                table.ForeignKey(name: "fk_audience_bulk_row_operation", column: x => x.operation_id,
                    principalSchema: "customer_audience", principalTable: "audience_bulk_operations",
                    principalColumn: "operation_id", onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex(name: "ix_audience_bulk_expiry", schema: "customer_audience",
            table: "audience_bulk_operations", columns: new[] { "status", "expires_at", "operation_id" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "audience_bulk_rows", schema: "customer_audience");
        migrationBuilder.DropTable(name: "audience_bulk_operations", schema: "customer_audience");
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder) => BulkCustomerAudienceModel.Build(modelBuilder);
}
