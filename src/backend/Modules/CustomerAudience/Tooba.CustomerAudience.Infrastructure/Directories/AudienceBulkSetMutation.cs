using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

// PostgreSQL owner-local set mutation, equivalent to the existing explicit assignment path.
// The caller owns admission, target validation, exact digest, serializable transaction and receipt.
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

        // Large freshly staged populations and freshly inserted states can have badly stale
        // PostgreSQL cardinality estimates. Prefer set joins for this owner transaction only.
        // Never change a database/session default, timeout, isolation, or revision predicate.
        // Small explicit-sized operations retain the normal planner.
        if (identity.MatchedCount >= 15_000)
            await db.Database.ExecuteSqlRawAsync(
                "SET LOCAL enable_nestloop = off; SET LOCAL plan_cache_mode = force_custom_plan", token);

        // Validate all expected versions and time invariants before writing, even for a no-op.
        var stale = await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value"
            FROM customer_audience.audience_bulk_rows r
            LEFT JOIN customer_audience.audience_customer_states s
              ON s.tenant_key = {tenant} AND s.market = {market} AND s.seller_key = {seller}
             AND s.customer_user_id = r.customer_user_id
            WHERE r.operation_id = {op}
              AND (COALESCE(s.revision, 0) <> r.expected_revision OR r.expected_revision = 9223372036854775807)
            LIMIT 1
            """).ToArrayAsync(token);
        if (stale.Length != 0) throw Conflict();

        // A changed state advances exactly once. For set-level this includes replacing a different level.
        // For group changes only the specified group is relevant. No-op rows never create a state.
        var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO customer_audience.audience_customer_states(tenant_key, market, seller_key, customer_user_id, revision)
            SELECT {tenant}, {market}, {seller}, r.customer_user_id, r.expected_revision + 1
            FROM customer_audience.audience_bulk_rows r
            LEFT JOIN customer_audience.audience_assignment_periods p
              ON p.tenant_key = {tenant} AND p.market = {market} AND p.seller_key = {seller}
             AND p.customer_user_id = r.customer_user_id AND p.kind = {k} AND p."to" IS NULL
             AND ({k} = 1 OR p.reference_id = CAST({reference} AS uuid))
            WHERE r.operation_id = {op}
              AND (({adding} AND p.reference_id IS DISTINCT FROM CAST({reference} AS uuid))
                   OR (NOT {adding} AND p.id IS NOT NULL))
            ORDER BY r.customer_user_id
            ON CONFLICT (tenant_key, market, seller_key, customer_user_id)
            DO UPDATE SET revision = EXCLUDED.revision
            WHERE audience_customer_states.revision = EXCLUDED.revision - 1
            """, token);
        if (changed < 0 || changed > identity.MatchedCount) throw Conflict();

        // Verify changed-set cardinality from the revised state, not from an in-memory ID list.
        // Unchanged rows have their original revision; serializable isolation rejects concurrent writers.
        var advanced = await db.Database.SqlQuery<int>($"""
            SELECT count(*)::integer AS "Value"
            FROM customer_audience.audience_bulk_rows r
            JOIN customer_audience.audience_customer_states s
              ON s.tenant_key = {tenant} AND s.market = {market} AND s.seller_key = {seller}
             AND s.customer_user_id = r.customer_user_id AND s.revision = r.expected_revision + 1
            WHERE r.operation_id = {op}
            """).ToArrayAsync(token);
        if (advanced.Length != 1 || advanced[0] != changed) throw Conflict();

        // Preserve the domain time invariant (End rejects a timestamp before From).
        var future = await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value"
            FROM customer_audience.audience_assignment_periods p
            JOIN customer_audience.audience_bulk_rows r ON r.operation_id = {op} AND r.customer_user_id = p.customer_user_id
            JOIN customer_audience.audience_customer_states s
              ON s.tenant_key = {tenant} AND s.market = {market} AND s.seller_key = {seller}
             AND s.customer_user_id = r.customer_user_id AND s.revision = r.expected_revision + 1
            WHERE p.tenant_key = {tenant} AND p.market = {market} AND p.seller_key = {seller}
              AND p.kind = {k} AND p."to" IS NULL AND ({k} = 1 OR p.reference_id = CAST({reference} AS uuid))
              AND p."from" > {now}
            LIMIT 1
            """).ToArrayAsync(token);
        if (future.Length != 0) throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);

        // Close periods first, preserving immediate partial unique indexes.
        var closed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE customer_audience.audience_assignment_periods p
            SET "to" = {now}, ended_by = {actor}
            FROM customer_audience.audience_bulk_rows r
            JOIN customer_audience.audience_customer_states s
              ON s.tenant_key = {tenant} AND s.market = {market} AND s.seller_key = {seller}
             AND s.customer_user_id = r.customer_user_id AND s.revision = r.expected_revision + 1
            WHERE r.operation_id = {op} AND p.customer_user_id = r.customer_user_id
              AND p.tenant_key = {tenant} AND p.market = {market} AND p.seller_key = {seller}
              AND p.kind = {k} AND p."to" IS NULL AND ({k} = 1 OR p.reference_id = CAST({reference} AS uuid))
            """, token);
        if (closed < 0 || closed > changed || (!adding && closed != changed)) throw Conflict();
        if (!adding) return changed;

        // Preserve the platform UUIDv7 layout using PostgreSQL 16 built-ins in the set insert.
        // 48-bit Unix milliseconds, version 7, random payload and RFC variant from gen_random_uuid.
        // No extension, migration or per-customer application round trip.
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO customer_audience.audience_assignment_periods
                (id, tenant_key, market, seller_key, customer_user_id, reference_id, kind, "from", assigned_by)
            SELECT (lpad(to_hex(floor(extract(epoch FROM clock_timestamp()) * 1000)::bigint), 12, '0')
                    || '7' || substr(replace(gen_random_uuid()::text, '-', ''), 14, 3)
                    || substr(replace(gen_random_uuid()::text, '-', ''), 17, 16))::uuid,
                {tenant}, {market}, {seller}, r.customer_user_id,
                CAST({reference} AS uuid), {k}, {now}, {actor}
            FROM customer_audience.audience_bulk_rows r
            JOIN customer_audience.audience_customer_states s
              ON s.tenant_key = {tenant} AND s.market = {market} AND s.seller_key = {seller}
             AND s.customer_user_id = r.customer_user_id AND s.revision = r.expected_revision + 1
            WHERE r.operation_id = {op}
            """, token);
        if (inserted != changed) throw Conflict();
        return changed;
    }

    private static ContractOperationException Conflict() => new(CustomerAudienceErrorCodes.Conflict);
}
