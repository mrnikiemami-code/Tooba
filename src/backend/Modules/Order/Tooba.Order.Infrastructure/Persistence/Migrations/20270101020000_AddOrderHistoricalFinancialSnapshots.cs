using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Order.Infrastructure.Persistence.Migrations;

/// <summary>Candidate additive original H2 schema. No historic order is backfilled; accepted
/// snapshot and H0 are immutable, operational rollout and retention require owner approval.</summary>
[DbContext(typeof(OrderDbContext))]
[Migration("20270101020000_AddOrderHistoricalFinancialSnapshots")]
public sealed class AddOrderHistoricalFinancialSnapshots : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        """
        CREATE TABLE "order".historical_financial_snapshots
        (
            checkout_id uuid NOT NULL,
            operation_id uuid NOT NULL,
            cart_id uuid NOT NULL,
            actor_user_id uuid NOT NULL,
            store_id uuid NOT NULL,
            schema_version integer NOT NULL,
            accepted_payable_minor bigint NOT NULL,
            original_capture_fingerprint character varying(64) NOT NULL,
            snapshot_fingerprint character varying(64) NOT NULL,
            payload_fingerprint character varying(64) NOT NULL,
            payload text NOT NULL,
            accepted_at_utc_ticks bigint NOT NULL,
            CONSTRAINT pk_order_historical_financial_snapshots PRIMARY KEY (checkout_id),
            CONSTRAINT fk_order_historical_financial_checkout FOREIGN KEY (checkout_id)
                REFERENCES "order".checkouts (checkout_id) ON DELETE RESTRICT,
            CONSTRAINT fk_order_historical_financial_original FOREIGN KEY (operation_id)
                REFERENCES "order".promotion_checkout_captures (operation_id) ON DELETE RESTRICT,
            CONSTRAINT ck_order_historical_financial_ids CHECK (checkout_id <> '00000000-0000-0000-0000-000000000000' AND operation_id <> '00000000-0000-0000-0000-000000000000' AND cart_id <> '00000000-0000-0000-0000-000000000000' AND actor_user_id <> '00000000-0000-0000-0000-000000000000' AND store_id <> '00000000-0000-0000-0000-000000000000'),
            CONSTRAINT ck_order_historical_financial_version CHECK (schema_version = 1 AND accepted_payable_minor >= 0 AND accepted_at_utc_ticks > 0),
            CONSTRAINT ck_order_historical_financial_digests CHECK (original_capture_fingerprint ~ '^[0-9a-f]{64}$' AND snapshot_fingerprint ~ '^[0-9a-f]{64}$' AND payload_fingerprint ~ '^[0-9a-f]{64}$' AND octet_length(payload) > 0)
        );
        CREATE UNIQUE INDEX ux_order_historical_financial_operation
            ON "order".historical_financial_snapshots (operation_id);
        -- Same forward-only original-history guard already owned by Order H0.
        CREATE TRIGGER trg_order_historical_financial_immutable
            BEFORE UPDATE OR DELETE ON "order".historical_financial_snapshots
            FOR EACH ROW EXECUTE FUNCTION "order".reject_promotion_checkout_capture_mutation();
        CREATE TRIGGER trg_order_historical_financial_no_truncate
            BEFORE TRUNCATE ON "order".historical_financial_snapshots
            FOR EACH STATEMENT EXECUTE FUNCTION "order".reject_promotion_checkout_capture_mutation();
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("order.promotion.recovery_schema_forward_only");
}
