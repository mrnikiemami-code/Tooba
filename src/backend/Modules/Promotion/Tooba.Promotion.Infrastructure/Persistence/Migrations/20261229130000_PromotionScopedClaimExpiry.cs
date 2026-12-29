using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Bound overdue scan to one verified economic namespace; the original global
/// expiry index remains for compatibility. Apply using normal pre-activation migration gate.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261229130000_PromotionScopedClaimExpiry")]
public sealed class PromotionScopedClaimExpiry : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE INDEX ix_pclaim_scope_expiry ON promotion.promotion_claims
            (scope_fingerprint, expires_at, claim_id) WHERE status = 'reserved' AND version = 1 AND guest_binding IS NULL AND actor_user_id IS NOT NULL AND customer_id IS NOT NULL;
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP INDEX promotion.ix_pclaim_scope_expiry;
        """);
}
