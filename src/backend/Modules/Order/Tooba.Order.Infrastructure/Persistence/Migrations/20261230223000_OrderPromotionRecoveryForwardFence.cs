using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Order.Infrastructure.Persistence;

namespace Tooba.Order.Infrastructure.Persistence.Migrations;

/// <summary>Keep durable Order recovery identity available when new promotion admission is stopped.
/// Invalid pre-existing compensation evidence is deliberately not rewritten or adopted.</summary>
[DbContext(typeof(OrderDbContext))]
[Migration("20261230223000_OrderPromotionRecoveryForwardFence")]
public sealed class OrderPromotionRecoveryForwardFence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AddCheckConstraint(
        name: "ck_order_promotion_compensation_binding", schema: "order", table: "accepted_promotion_intents",
        sql: "promotion_post_checkout_compensation_event_id IS NULL OR COALESCE(promotion_post_checkout_compensation_event_id <> promotion_post_checkout_operation_id AND promotion_post_checkout_compensation_event_id <> operation_id AND length(promotion_post_checkout_compensation_reference) = 86 AND promotion_post_checkout_compensation_reference ~ '^owner-compensation-v1:[0-9A-F]{64}$', false)");

    // Earlier Order migrations can drop accepted intents even if a remote Reserve outcome
    // is unknown. Keep the entire schema and use an admission-closed compatible binary.
    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("order.promotion.recovery_schema_forward_only");
}
