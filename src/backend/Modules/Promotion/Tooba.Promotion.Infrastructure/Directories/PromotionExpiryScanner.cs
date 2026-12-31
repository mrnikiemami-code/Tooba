using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Persistence;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Cursor is internal, scope-bound and used only for fair scan continuation.
// It is not authority, a reservation, or a persisted claim change.
internal sealed record PromotionExpiryCursor(CampaignPolicyScope Scope, DateTimeOffset ExpiresAt, Guid ClaimId);
internal sealed record PromotionExpiryCandidate(PromotionTerminalTarget Target, Guid ClaimId, Guid CheckoutId,
    Guid OrderIntentId, long Version);
internal sealed record PromotionExpiryPage(IReadOnlyList<PromotionExpiryCandidate> Candidates, PromotionExpiryCursor? Next);

/// <summary>Bounded read-only primary scan of overdue claims. No locks held across Order
/// verification. The scoped partial index supports both initial and keyset continuation scans.</summary>
internal sealed class PromotionExpiryScanner(DbContextOptions<PromotionDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user)
{
    internal const int MaxBatchSize = 100;

    internal sealed class CandidateRow
    {
        public Guid ClaimId { get; set; }
        public Guid CheckoutId { get; set; }
        public Guid OrderIntentId { get; set; }
        public Guid CartId { get; set; }
        public Guid ActorUserId { get; set; }
        public Guid CustomerId { get; set; }
        public long Version { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset ScannedAt { get; set; }
    }

    internal async Task<PromotionExpiryPage?> ScanAsync(CampaignPolicyScope scope, PromotionExpiryCursor? after, int limit,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current; var store = stores.Current;
        bool Current() => System.Transactions.Transaction.Current is null && !user.IsAuthenticated && user.UserId is null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        if (!Current() || limit is < 1 or > MaxBatchSize || budget is null
            || after is not null && (after.Scope != scope || after.ClaimId == Guid.Empty || after.ExpiresAt.Offset != TimeSpan.Zero
                || after.ExpiresAt.UtcTicks % 10 != 0)) return null;
        try
        {
            budget.ChargeWork(8L * limit);
            budget.ChargePayload(512L * limit);
            var ns = CampaignEconomicPublicationPolicy.ScopeHash(scope, budget, token);
            await using var db = new PromotionDbContext(options);
            if (!Current() || !db.Database.IsNpgsql()
                || !string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal))
                return null;
            var primary = await db.Database.SqlQuery<bool>($"SELECT NOT pg_is_in_recovery() AS \"Value\"").ToArrayAsync(token);
            if (primary.Length != 1 || !primary[0] || !Current()) return null;
            // statement_timestamp() is stable for the index range; authoritative expiry time
            // is rechecked with clock_timestamp() under the terminal writer's locks.
            FormattableString query = after is null ? (FormattableString)$"""
                SELECT claim_id AS "ClaimId", checkout_id AS "CheckoutId", order_intent_id AS "OrderIntentId",
                    cart_id AS "CartId", actor_user_id AS "ActorUserId", customer_id AS "CustomerId",
                    version AS "Version", expires_at AS "ExpiresAt", statement_timestamp() AS "ScannedAt"
                FROM promotion.promotion_claims WHERE scope_fingerprint={ns} AND status='reserved'
                    AND version=1 AND guest_binding IS NULL AND actor_user_id IS NOT NULL AND customer_id IS NOT NULL
                    AND expires_at <= statement_timestamp() AND NOT pg_is_in_recovery()
                ORDER BY expires_at,claim_id LIMIT {limit}
                """ : (FormattableString)$"""
                SELECT claim_id AS "ClaimId", checkout_id AS "CheckoutId", order_intent_id AS "OrderIntentId",
                    cart_id AS "CartId", actor_user_id AS "ActorUserId", customer_id AS "CustomerId",
                    version AS "Version", expires_at AS "ExpiresAt", statement_timestamp() AS "ScannedAt"
                FROM promotion.promotion_claims WHERE scope_fingerprint={ns} AND status='reserved'
                    AND version=1 AND guest_binding IS NULL AND actor_user_id IS NOT NULL AND customer_id IS NOT NULL
                    AND expires_at <= statement_timestamp() AND NOT pg_is_in_recovery()
                    AND (expires_at,claim_id) > ({after.ExpiresAt},{after.ClaimId})
                ORDER BY expires_at,claim_id LIMIT {limit}
                """;
            var rows = await db.Database.SqlQuery<CandidateRow>(query).ToArrayAsync(token);
            if (!Current() || rows.Length > limit) return null;
            var candidates = new List<PromotionExpiryCandidate>(rows.Length);
            foreach (var row in rows)
            {
                token.ThrowIfCancellationRequested();
                if (row.Version != 1 || row.ClaimId == Guid.Empty || row.CheckoutId == Guid.Empty || row.OrderIntentId == Guid.Empty
                    || row.CartId == Guid.Empty || row.ActorUserId == Guid.Empty || row.CustomerId == Guid.Empty
                    || row.ExpiresAt.Offset != TimeSpan.Zero || row.ExpiresAt.UtcTicks % 10 != 0) return null;
                candidates.Add(new(new(scope, new(row.ActorUserId, row.CustomerId, null), row.CartId, row.ExpiresAt),
                    row.ClaimId, row.CheckoutId, row.OrderIntentId, row.Version));
            }
            // A blocked/unapproved oldest claim does not starve later rows. A caller retains
            // the returned cursor for its next scheduled batch and wraps when Next is null.
            var next = rows.Length == limit ? new PromotionExpiryCursor(scope, rows[^1].ExpiresAt, rows[^1].ClaimId) : null;
            if (!Current()) return null;
            PromotionClaimTelemetry.ExpiryPage(rows.Length, rows.Length == limit,
                after is null && rows.Length > 0 ? (rows[0].ScannedAt - rows[0].ExpiresAt).TotalSeconds : null);
            return new(candidates.AsReadOnly(), next);
        }
        catch (Exception ex) when (ex is NpgsqlException or CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return null;
        }
    }
}
