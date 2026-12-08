using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.CustomerAudience.Infrastructure.Persistence.Migrations;

/// <summary>Hand-authored initial migration; must pass EF model parity and both existing DEV edition checks before activation.</summary>
[DbContext(typeof(CustomerAudienceDbContext))]
[Migration("20261208070532_InitialCustomerAudience")]
public sealed class InitialCustomerAudience : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("customer_audience");
        migrationBuilder.CreateTable(
            name: "audience_masters", schema: "customer_audience",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                market = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                seller_key = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                revision = table.Column<long>(type: "bigint", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                retired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audience_masters", x => x.id);
                table.UniqueConstraint("ak_audience_master_scope", x => new { x.id, x.tenant_key, x.market, x.seller_key, x.kind });
                table.CheckConstraint("ck_audience_master_kind", "kind IN (1, 2)");
                table.CheckConstraint("ck_audience_master_revision", "revision >= 1");
                table.CheckConstraint("ck_audience_master_retirement", "(is_active AND retired_at IS NULL) OR (NOT is_active AND retired_at IS NOT NULL)");
            });

        migrationBuilder.CreateTable(
            name: "audience_customer_states", schema: "customer_audience",
            columns: table => new
            {
                tenant_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                market = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                seller_key = table.Column<Guid>(type: "uuid", nullable: false),
                customer_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                revision = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audience_customer_states", x => new { x.tenant_key, x.market, x.seller_key, x.customer_user_id });
                table.CheckConstraint("ck_audience_state_revision", "revision >= 0");
            });

        migrationBuilder.CreateTable(
            name: "audience_master_labels", schema: "customer_audience",
            columns: table => new
            {
                master_id = table.Column<Guid>(type: "uuid", nullable: false),
                language_id = table.Column<Guid>(type: "uuid", nullable: false),
                text = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audience_master_labels", x => new { x.master_id, x.language_id });
                table.ForeignKey(name: "fk_audience_label_master", column: x => x.master_id,
                    principalSchema: "customer_audience", principalTable: "audience_masters", principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "audience_assignment_periods", schema: "customer_audience",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                market = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                seller_key = table.Column<Guid>(type: "uuid", nullable: false),
                customer_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                reference_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                @from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                assigned_by = table.Column<Guid>(type: "uuid", nullable: false),
                ended_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audience_assignment_periods", x => x.id);
                table.CheckConstraint("ck_audience_period_kind", "kind IN (1, 2)");
                table.CheckConstraint("ck_audience_period_end", "(\"to\" IS NULL AND ended_by IS NULL) OR (\"to\" IS NOT NULL AND ended_by IS NOT NULL AND \"to\" >= \"from\")");
                table.ForeignKey(name: "fk_audience_period_state", columns: x => new { x.tenant_key, x.market, x.seller_key, x.customer_user_id },
                    principalSchema: "customer_audience", principalTable: "audience_customer_states", principalColumns: new[] { "tenant_key", "market", "seller_key", "customer_user_id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(name: "fk_audience_period_master", columns: x => new { x.reference_id, x.tenant_key, x.market, x.seller_key, x.kind },
                    principalSchema: "customer_audience", principalTable: "audience_masters", principalColumns: new[] { "id", "tenant_key", "market", "seller_key", "kind" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "ux_audience_master_code", schema: "customer_audience", table: "audience_masters", columns: new[] { "tenant_key", "market", "seller_key", "kind", "code" }, unique: true);
        migrationBuilder.CreateIndex(name: "ix_audience_master_active", schema: "customer_audience", table: "audience_masters", columns: new[] { "tenant_key", "market", "seller_key", "kind", "is_active", "id" });
        migrationBuilder.CreateIndex(name: "ix_audience_period_master_scope", schema: "customer_audience", table: "audience_assignment_periods", columns: new[] { "reference_id", "tenant_key", "market", "seller_key", "kind" });
        migrationBuilder.CreateIndex(name: "ux_audience_current_level", schema: "customer_audience", table: "audience_assignment_periods", columns: new[] { "tenant_key", "market", "seller_key", "customer_user_id" }, unique: true, filter: "kind = 1 AND \"to\" IS NULL");
        migrationBuilder.CreateIndex(name: "ux_audience_current_group", schema: "customer_audience", table: "audience_assignment_periods", columns: new[] { "tenant_key", "market", "seller_key", "customer_user_id", "reference_id" }, unique: true, filter: "kind = 2 AND \"to\" IS NULL");
        migrationBuilder.CreateIndex(name: "ix_audience_customer_history", schema: "customer_audience", table: "audience_assignment_periods", columns: new[] { "tenant_key", "market", "seller_key", "customer_user_id", "from", "id" });
        migrationBuilder.CreateIndex(name: "ix_audience_current_reference", schema: "customer_audience", table: "audience_assignment_periods", columns: new[] { "reference_id", "customer_user_id" }, filter: "\"to\" IS NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "audience_assignment_periods", schema: "customer_audience");
        migrationBuilder.DropTable(name: "audience_master_labels", schema: "customer_audience");
        migrationBuilder.DropTable(name: "audience_customer_states", schema: "customer_audience");
        migrationBuilder.DropTable(name: "audience_masters", schema: "customer_audience");
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        InitialCustomerAudienceModel.Build(modelBuilder);
}
