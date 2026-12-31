using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Persistence;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

[Flags]
internal enum PromotionReconciliationFault
{
    None = 0, Balance = 1, Membership = 2, Demand = 4, Journal = 8, Receipt = 16, Outbox = 32
}

// Only a completed read-only consistent snapshot may produce this evidence.
// No raw customer, order, receipt payload, bucket key or economic amount is exposed.
internal sealed record PromotionReconciliationEvidence(CampaignPolicyScope Scope, DateTimeOffset ObservedAt,
    PromotionReconciliationFault Faults, int Findings);

/// <summary>Idempotent, durable admission latch. Separate transaction from reconciliation;
/// only a confirmed financial discrepancy can close admission. No repair/unstop operation.
/// Generation is locked exclusively only for this rare stop; reserve uses its existing shared fence.</summary>
internal sealed class PromotionReconciliationStopStore(DbContextOptions<PromotionDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, ILogger<PromotionReconciliationStopStore> logger)
{
    internal static Task<bool> IsStoppedAsync(PromotionDbContext db, string scopeHash, CancellationToken token) =>
        db.Set<PromotionReconciliationStopRow>().AsNoTracking().AnyAsync(x => x.ScopeFingerprint == scopeHash, token);

    internal async Task<bool> StopAsync(PromotionReconciliationEvidence evidence, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var scope = evidence?.Scope;
        var context = commerce.Current; var store = stores.Current;
        bool Current() => System.Transactions.Transaction.Current is null && !user.IsAuthenticated && user.UserId is null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        if (evidence is null || scope is null || budget is null || evidence.Findings <= 0
            || evidence.Faults == PromotionReconciliationFault.None || ((int)evidence.Faults & ~63) != 0
            || evidence.ObservedAt.Offset != TimeSpan.Zero || evidence.ObservedAt.UtcTicks % 10 != 0 || !Current()) return false;
        var hash = CampaignEconomicPublicationPolicy.ScopeHash(scope, budget, token);
        logger.LogCritical("Promotion reconciliation discrepancy in scope {ScopeHash}; categories {FaultMask}; count {Count}",
            hash, (int)evidence.Faults, evidence.Findings);
        try
        {
            await using var db = new PromotionDbContext(options);
            if (!Current() || !db.Database.IsNpgsql()
                || !string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal))
                return false;
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '2s'", token);
            var locked = await db.Database.SqlQuery<long>($"""
                SELECT version AS "Value" FROM promotion.promotion_generation WHERE id=1 AND NOT pg_is_in_recovery() FOR UPDATE
                """).ToArrayAsync(token);
            if (locked.Length != 1 || !Current()) return false;
            var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO promotion.promotion_reconciliation_stops (scope_fingerprint,observed_at,stopped_at,fault_mask,finding_count)
                SELECT {hash},{evidence.ObservedAt},clock_timestamp(),{(int)evidence.Faults},{evidence.Findings}
                WHERE {evidence.ObservedAt} <= clock_timestamp()
                ON CONFLICT (scope_fingerprint) DO NOTHING
                """, token);
            if (inserted != 1 && !await IsStoppedAsync(db, hash, token) || !Current()) return false;
            token.ThrowIfCancellationRequested();
            await tx.CommitAsync(CancellationToken.None);
            return true;
        }
        catch (Exception ex) when (ex is NpgsqlException or DbUpdateException)
        {
            // A stop is monotone; a lost ack or lock timeout never means the scope is safe.
            logger.LogCritical("Promotion reconciliation admission stop unconfirmed: {FailureType}", ex.GetType().Name);
            return false;
        }
    }
}
