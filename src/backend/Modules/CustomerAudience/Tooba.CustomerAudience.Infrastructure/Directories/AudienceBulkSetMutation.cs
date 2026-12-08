using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

// Owner-local, transaction-scoped set mutation. No persistent schema or planner setting changes.
// The caller owns admission, exact digest, target validation, serializable transaction and receipt.
internal static class AudienceBulkSetMutation
{
    internal static async Task<int> ApplyAsync(CustomerAudienceDbContext db, AudienceBulkIdentity identity,
        AudienceReferenceKind kind, bool adding, DateTimeOffset now, CancellationToken token)
    {
        if (db.Database.CurrentTransaction is null) throw Conflict();
        var op = identity.OperationId;
        var tenant = identity.Scope.TenantId ?? "";
        var market = identity.Scope.Market;
        var seller = identity.Scope.SellerPartyId ?? Guid.Empty;
        var reference = identity.ReferenceId ?? Guid.Empty;
        var k = (int)kind;
        var actor = identity.Actor;

        // Copy the exact staged set into a private PostgreSQL transaction-local relation.
        // Analyze only this relation, not shared tables: fresh stage/state rows can have stale estimates.
        // ON COMMIT DROP and transactional DDL also remove it on rollback or cancellation.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TEMP TABLE audience_bulk_commit_selection (
                customer_user_id uuid PRIMARY KEY, expected_revision bigint NOT NULL
            ) ON COMMIT DROP
            """, token);
        var selected = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO pg_temp.audience_bulk_commit_selection(customer_user_id, expected_revision)
            SELECT customer_user_id, expected_revision
            FROM customer_audience.audience_bulk_rows WHERE operation_id = {op}
            """, token);
        if (selected != identity.MatchedCount) throw Conflict();
        await db.Database.ExecuteSqlRawAsync("ANALYZE pg_temp.audience_bulk_commit_selection", token);

        // Validate all expected versions, including no-ops, before any permanent write.
        var stale = await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value"
            FROM pg_temp.audience_bulk_commit_selection r
            LEFT JOIN customer_audience.audience_customer_states s
              ON s.tenant_key = {tenant} AND s.market = {market} AND s.seller_key = {seller}
             AND s.customer_user_id = r.customer_user_id
            WHERE COALESCE(s.revision, 0) <> r.expected_revision OR r.expected_revision = 9223372036854775807
            LIMIT 1
            """).ToArrayAsync(token);
        if (stale.Length != 0) throw Conflict();

        // Freeze the changed set once, including the exact open history period to close.
        // Never rediscover it by joining newly inserted states to the stage after the upsert.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TEMP TABLE audience_bulk_commit_changes (
                customer_user_id uuid PRIMARY KEY, expected_revision bigint NOT NULL,
                period_id uuid, period_from timestamp with time zone
            ) ON COMMIT DROP
            """, token);
        var expectedChanged = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO pg_temp.audience_bulk_commit_changes(customer_user_id, expected_revision, period_id, period_from)
            SELECT r.customer_user_id, r.expected_revision, p.id, p."from"
            FROM pg_temp.audience_bulk_commit_selection r
            LEFT JOIN customer_audience.audience_assignment_periods p
              ON p.tenant_key = {tenant} AND p.market = {market} AND p.seller_key = {seller}
             AND p.customer_user_id = r.customer_user_id AND p.kind = {k} AND p."to" IS NULL
             AND ({k} = 1 OR p.reference_id = CAST({reference} AS uuid))
            WHERE ({adding} AND p.reference_id IS DISTINCT FROM CAST({reference} AS uuid))
               OR (NOT {adding} AND p.id IS NOT NULL)
            """, token);
        if (expectedChanged < 0 || expectedChanged > selected) throw Conflict();
        if (expectedChanged == 0) return 0;
        await db.Database.ExecuteSqlRawAsync("ANALYZE pg_temp.audience_bulk_commit_changes", token);

        var future = await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM pg_temp.audience_bulk_commit_changes
            WHERE period_from > {now} LIMIT 1
            """).ToArrayAsync(token);
        if (future.Length != 0) throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);
        var expectedClosed = await db.Database.SqlQuery<int>($"""
            SELECT count(period_id)::integer AS "Value" FROM pg_temp.audience_bulk_commit_changes
            """).SingleAsync(token);

        // The row count from the guarded write is compared against the frozen independent set.
        // No-op rows never create a state. A stale write or concurrent serialization failure aborts all.
        var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO customer_audience.audience_customer_states(tenant_key, market, seller_key, customer_user_id, revision)
            SELECT {tenant}, {market}, {seller}, r.customer_user_id, r.expected_revision + 1
            FROM pg_temp.audience_bulk_commit_changes r ORDER BY r.customer_user_id
            ON CONFLICT (tenant_key, market, seller_key, customer_user_id)
            DO UPDATE SET revision = EXCLUDED.revision
            WHERE audience_customer_states.revision = EXCLUDED.revision - 1
            """, token);
        if (changed != expectedChanged) throw Conflict();

        // Exact period IDs, owner predicates and cardinality protect historical integrity.
        // Close before inserting to preserve immediate partial unique indexes.
        if (expectedClosed != 0)
        {
            var closed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE customer_audience.audience_assignment_periods p
                SET "to" = {now}, ended_by = {actor}
                FROM pg_temp.audience_bulk_commit_changes r
                WHERE p.id = r.period_id AND p.customer_user_id = r.customer_user_id
                  AND p.tenant_key = {tenant} AND p.market = {market} AND p.seller_key = {seller}
                  AND p.kind = {k} AND p."to" IS NULL AND ({k} = 1 OR p.reference_id = CAST({reference} AS uuid))
                """, token);
            if (closed != expectedClosed) throw Conflict();
        }
        if (!adding)
        {
            if (expectedClosed != changed) throw Conflict();
            return changed;
        }

        // Same UUIDv7 layout, no extension or application-side customer array.
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO customer_audience.audience_assignment_periods
                (id, tenant_key, market, seller_key, customer_user_id, reference_id, kind, "from", assigned_by)
            SELECT (lpad(to_hex(floor(extract(epoch FROM clock_timestamp()) * 1000)::bigint), 12, '0')
                    || '7' || substr(replace(gen_random_uuid()::text, '-', ''), 14, 3)
                    || substr(replace(gen_random_uuid()::text, '-', ''), 17, 16))::uuid,
                {tenant}, {market}, {seller}, r.customer_user_id,
                CAST({reference} AS uuid), {k}, {now}, {actor}
            FROM pg_temp.audience_bulk_commit_changes r
            """, token);
        if (inserted != changed) throw Conflict();
        return changed;
    }

    private static ContractOperationException Conflict() => new(CustomerAudienceErrorCodes.Conflict);
}
