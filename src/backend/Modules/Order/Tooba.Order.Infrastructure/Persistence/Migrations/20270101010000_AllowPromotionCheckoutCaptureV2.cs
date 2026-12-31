using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Order.Infrastructure.Persistence.Migrations;

/// <summary>Candidate H0 schema-2 payload retains exact original S15 proposal. Existing schema-1
/// rows stay immutable and unavailable for the new materializer; never regenerate missing history.</summary>
[DbContext(typeof(OrderDbContext))]
[Migration("20270101010000_AllowPromotionCheckoutCaptureV2")]
public sealed class AllowPromotionCheckoutCaptureV2 : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        """
        ALTER TABLE "order".promotion_checkout_captures
            DROP CONSTRAINT ck_order_promotion_checkout_capture_versions,
            ADD CONSTRAINT ck_order_promotion_checkout_capture_versions
                CHECK (cart_version >= 0 AND schema_version IN (1, 2) AND captured_at_utc_ticks > 0);
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("order.promotion.recovery_schema_forward_only");
}
