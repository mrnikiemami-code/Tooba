using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class PromotionReconciliationReader
{
    internal sealed class CouponProjection
    {
        public Guid TokenId { get; set; }
        public bool Drift { get; set; }
    }

    // Indexed scope/token seek with at most limit tokens; per-token aggregation is
    // in the background read-only snapshot, never on the checkout path. Inherits
    // the statement timeout and cancellation, so a very hot token is incomplete
    // rather than a false clean audit. Only fault bits leave this method.
    private static async Task<LanePage> ReadCouponPageAsync(PromotionDbContext db, CampaignPolicyScope scope,
        string ns, PromotionReconciliationCursor cursor, int limit, PageFaults faults, CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<CouponProjection>($"""
            WITH page AS MATERIALIZED (
                SELECT token_id,reserved_uses,spent_uses,version,revoked_at,use_limit
                FROM promotion.promotion_coupon_tokens
                WHERE scope_fingerprint={ns} AND token_id>{cursor.AfterId}
                ORDER BY token_id LIMIT {limit})
            SELECT p.token_id AS "TokenId",
                (p.reserved_uses<0 OR p.spent_uses<0
                 OR (p.use_limit IS NOT NULL AND p.reserved_uses::numeric+p.spent_uses::numeric>p.use_limit)
                 OR p.reserved_uses<>r.held OR p.spent_uses<>r.spent
                 OR p.reserved_uses<>COALESCE(j.reserved_delta,0) OR p.spent_uses<>COALESCE(j.spent_delta,0)
                 OR p.version::numeric<>1+j.movements::numeric+CASE WHEN p.revoked_at IS NULL THEN 0 ELSE 1 END
                 OR COALESCE(j.last_version,1)>p.version) AS "Drift"
            FROM page p
            CROSS JOIN LATERAL (
                SELECT COUNT(*) FILTER (WHERE status='reserved') AS held,
                    COUNT(*) FILTER (WHERE spent_use) AS spent
                FROM promotion.promotion_coupon_redemptions WHERE token_id=p.token_id) r
            CROSS JOIN LATERAL (
                SELECT SUM(reserved_delta) AS reserved_delta,SUM(spent_delta) AS spent_delta,
                    COUNT(*) AS movements,MAX(token_version) AS last_version
                FROM promotion.promotion_coupon_movements WHERE token_id=p.token_id) j
            ORDER BY p.token_id
            """).ToArrayAsync(ct);
        foreach (var row in rows)
            if (row.Drift) faults.Add(PromotionReconciliationFault.Balance);
        return new(rows.Length, rows.Length == limit ? new(scope, PromotionReconciliationLane.Coupons, rows[^1].TokenId)
            : new(scope, PromotionReconciliationLane.Outbox));
    }
}
