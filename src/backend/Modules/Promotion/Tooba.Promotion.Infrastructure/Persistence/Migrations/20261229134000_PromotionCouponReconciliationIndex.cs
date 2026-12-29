using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PromotionDbContext))]
[Migration("20261229134000_PromotionCouponReconciliationIndex")]
public sealed class PromotionCouponReconciliationIndex : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.CreateIndex(
        name: "ix_coupon_token_scope_id", schema: "promotion", table: "promotion_coupon_tokens",
        columns: new[] { "scope_fingerprint", "token_id" });

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropIndex(
        name: "ix_coupon_token_scope_id", schema: "promotion", table: "promotion_coupon_tokens");
}
