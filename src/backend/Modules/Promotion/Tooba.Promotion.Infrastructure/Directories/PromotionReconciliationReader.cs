using System.Data;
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

internal enum PromotionReconciliationLane { Claims = 1, Buckets, Outbox, Coupons }

// Claim/outbox lanes page by ID. Bucket lane advances one historically scoped campaign at
// a time and then its complete bucket keys; a null bucket key means move to the next campaign.
internal sealed record PromotionReconciliationCursor(CampaignPolicyScope Scope, PromotionReconciliationLane Lane,
    Guid AfterId = default, string? AfterBucket = null);
internal sealed record PromotionReconciliationPage(PromotionReconciliationLane Lane, int CheckedRows,
    PromotionReconciliationEvidence? Evidence, PromotionReconciliationCursor? Next);

/// <summary>Read-only, bounded REPEATABLE READ primary snapshots. Each page validates all
/// related evidence in one snapshot; pages are not presented as one atomic whole-scope audit.
/// No row locks or amount/identity export, no automatic adjustment, no checkout-path aggregation.</summary>
internal sealed partial class PromotionReconciliationReader(DbContextOptions<PromotionDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user)
{
    internal const int MaxPageSize = 100;
    private sealed class PageFaults
    {
        internal PromotionReconciliationFault Mask { get; private set; }
        internal int Findings { get; private set; }
        internal void Add(PromotionReconciliationFault fault)
        {
            if (fault == PromotionReconciliationFault.None) return;
            Mask |= fault; Findings++;
        }
    }

    internal async Task<PromotionReconciliationPage?> ReadAsync(CampaignPolicyScope scope, PromotionReconciliationCursor? cursor,
        int limit, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current; var store = stores.Current;
        bool Current() => System.Transactions.Transaction.Current is null && !user.IsAuthenticated && user.UserId is null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        var start = cursor ?? new(scope, PromotionReconciliationLane.Claims);
        if (!Current() || start.Scope != scope || !Enum.IsDefined(start.Lane) || limit is < 1 or > MaxPageSize || budget is null
            || start.AfterBucket is not null && (start.Lane != PromotionReconciliationLane.Buckets
                || start.AfterId == Guid.Empty || string.IsNullOrWhiteSpace(start.AfterBucket) || start.AfterBucket.Length > 1024))
            return null;

        // Bounded server-side work even for a hot lifetime bucket. Timeout is an incomplete
        // audit, never a zero-drift result. Reduce page size or use an approved offline lane.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var ct = deadline.Token;
        try
        {
            budget.ChargeWork(16L * limit);
            budget.ChargePayload(32_768L * limit);
            var ns = CampaignEconomicPublicationPolicy.ScopeHash(scope, budget, ct);
            await using var db = new PromotionDbContext(options);
            if (!Current() || !db.Database.IsNpgsql()
                || !string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal))
                return null;
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", ct);
            var stamps = await db.Database.SqlQuery<DateTimeOffset>($"""
                SELECT transaction_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
                """).ToArrayAsync(ct);
            if (stamps.Length != 1 || !Current()) return null;
            var faults = new PageFaults();
            var page = start.Lane switch
            {
                PromotionReconciliationLane.Claims => await ReadClaimPageAsync(db, scope, ns, start, limit, faults, budget, ct),
                PromotionReconciliationLane.Buckets => await ReadBucketPageAsync(db, scope, ns, start, limit, faults, ct),
                PromotionReconciliationLane.Coupons => await ReadCouponPageAsync(db, scope, ns, start, limit, faults, ct),
                PromotionReconciliationLane.Outbox => await ReadOutboxPageAsync(db, scope, ns, start, limit, faults, budget, ct),
                _ => throw new InvalidOperationException("promotion.reconciliation_lane_invalid")
            };
            if (!Current()) return null;
            await tx.CommitAsync(ct);
            if (!Current()) return null;
            var evidence = faults.Mask == PromotionReconciliationFault.None ? null
                : new PromotionReconciliationEvidence(scope, stamps[0], faults.Mask, faults.Findings);
            return new(start.Lane, page.Rows, evidence, page.Next);
        }
        catch (Exception ex) when (ex is NpgsqlException or CampaignCompositionBudgetExceededException or OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            return null;
        }
    }

    private sealed record LanePage(int Rows, PromotionReconciliationCursor? Next);

    internal sealed class BucketProjection
    {
        public string BucketKey { get; set; } = "";
        public bool Drift { get; set; }
    }

    private static async Task<LanePage> ReadBucketPageAsync(PromotionDbContext db, CampaignPolicyScope scope, string ns,
        PromotionReconciliationCursor cursor, int limit, PageFaults faults, CancellationToken ct)
    {
        Guid campaign;
        if (cursor.AfterBucket is not null)
        {
            var matching = await db.Database.SqlQuery<Guid>($"""
                SELECT campaign_id AS "Value" FROM promotion.campaign_publications
                WHERE scope_fingerprint={ns} AND campaign_id={cursor.AfterId} LIMIT 1
                """).ToArrayAsync(ct);
            if (matching.Length != 1) throw new CampaignRewardResourceLimitException();
            campaign = matching[0];
        }
        else
        {
            var next = await db.Database.SqlQuery<Guid>($"""
                SELECT DISTINCT campaign_id AS "Value" FROM promotion.campaign_publications
                WHERE scope_fingerprint={ns} AND campaign_id>{cursor.AfterId}
                ORDER BY campaign_id LIMIT 1
                """).ToArrayAsync(ct);
            if (next.Length == 0) return new(0, new(scope, PromotionReconciliationLane.Coupons));
            campaign = next[0];
        }
        // Counters are campaign-local, not claim-scope-local. A campaign may have historical
        // publications in another market. Compare *all* obligations of that exact bucket,
        // returning only a fault bit, never other scope amounts or identifiers.
        var after = cursor.AfterBucket ?? "";
        var rows = await db.Database.SqlQuery<BucketProjection>($"""
            WITH page AS MATERIALIZED (
                SELECT campaign_id,bucket_key,reserved,consumed FROM promotion.promotion_capacity
                WHERE campaign_id={campaign} AND bucket_key>{after}
                ORDER BY bucket_key LIMIT {limit})
            SELECT b.bucket_key AS "BucketKey",
                (b.reserved<0 OR b.consumed<0 OR b.reserved<>COALESCE(d.open_units,0)
                 OR b.consumed<>COALESCE(d.used_units,0) OR b.reserved<>COALESCE(j.reserved_delta,0)
                 OR b.consumed<>COALESCE(j.consumed_delta,0)) AS "Drift"
            FROM page b
            LEFT JOIN LATERAL (
                SELECT SUM(d.units) FILTER (WHERE c.status='reserved') AS open_units,
                    SUM(d.units) FILTER (WHERE c.status='consumed') AS used_units
                FROM promotion.promotion_claim_demands d JOIN promotion.promotion_claims c ON c.claim_id=d.claim_id
                WHERE d.campaign_id=b.campaign_id AND d.bucket_key=b.bucket_key) d ON true
            LEFT JOIN LATERAL (
                SELECT SUM(j.reserved_delta) AS reserved_delta,SUM(j.consumed_delta) AS consumed_delta
                FROM promotion.promotion_capacity_movements j
                WHERE j.campaign_id=b.campaign_id AND j.bucket_key=b.bucket_key) j ON true
            ORDER BY b.bucket_key
            """).ToArrayAsync(ct);
        foreach (var row in rows) if (row.Drift) faults.Add(PromotionReconciliationFault.Balance);
        var nextCursor = new PromotionReconciliationCursor(scope, PromotionReconciliationLane.Buckets, campaign,
            rows.Length == limit ? rows[^1].BucketKey : null);
        return new(rows.Length, nextCursor);
    }
}
