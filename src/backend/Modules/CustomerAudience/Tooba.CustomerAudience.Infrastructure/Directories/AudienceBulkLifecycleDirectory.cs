using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Application.Assignments.Bulk;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.CustomerAudience.Infrastructure.Maintenance;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

/// <summary>پایان عملیات بدون تغییر عضویت؛ حفظ هویت و رسید، حذف صرفاً ردیف‌های موقت.</summary>
public sealed class AudienceBulkLifecycleDirectory(CustomerAudienceDbContext db, AudienceScopeGuard guard, IClock clock, ICurrentCommerceContext commerce)
    : IAudienceBulkCancellationStore, IAudienceBulkExpiryStore
{
    private const int CleanupRowLimit = 200;
    private const int WorkerCleanupRowLimit = 2000;
    /// <inheritdoc />
    public async Task<AudienceBulkPreparation> CancelAsync(AudienceBulkIdentity identity, long expectedRevision,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var kind = identity.Action switch
        {
            AudienceAssignmentAction.SetLevel or AudienceAssignmentAction.ClearLevel => AudienceReferenceKind.MembershipLevel,
            AudienceAssignmentAction.AddGroup or AudienceAssignmentAction.RemoveGroup => AudienceReferenceKind.CustomerGroup,
            _ => throw Error(CustomerAudienceErrorCodes.Invalid)
        };
        guard.Require(identity.Scope, kind);
        if (identity.OperationId == Guid.Empty || identity.Actor == Guid.Empty || expectedRevision <= 0)
            throw Error(CustomerAudienceErrorCodes.Invalid);

        return await InTransactionAsync(async ct =>
        {
            var operation = await Scoped(identity.Scope).SingleOrDefaultAsync(x =>
                x.OperationId == identity.OperationId && x.Actor == identity.Actor, ct)
                ?? throw Error(CustomerAudienceErrorCodes.Missing);
            operation.RequireIdentity(identity);
            if (operation.CancelOrReplay(expectedRevision, clock.UtcNow.ToUniversalTime()))
            {
                await db.SaveChangesAsync(ct);
                await DeleteRowsAsync(operation.OperationId, ct);
            }
            return new AudienceBulkPreparation(operation.OperationId, operation.Status, operation.Revision,
                operation.ExpiresAt, operation.MatchedCount);
        }, token);
    }

    /// <inheritdoc />
    public async Task<AudienceBulkExpiryResult?> ExpireNextAsync(AudienceScope scope, CancellationToken token)
    {
        // Both kinds have identical owner-scope rules; no implicit tenant/market/seller enumeration.
        guard.Require(scope, AudienceReferenceKind.MembershipLevel);
        return await ExpireCoreAsync(Scoped(scope), false, CleanupRowLimit, token);
    }

    // Only the module worker calls this internal seam, in a fresh context reconstructed
    // from the platform poll target. Never bind it to a request or accept an owner from HTTP.
    internal Task<AudienceBulkExpiryResult?> ExpireForWorkerAsync(bool preferResidue, CancellationToken token)
    {
        var tenant = AudienceBulkMaintenanceScope.RequireTenantKey(commerce.Current);
        var owned = db.Set<AudienceBulkOperation>().Where(x => x.TenantKey == tenant);
        if (tenant.Length != 0) owned = owned.Where(x => x.SellerKey == Guid.Empty);
        return ExpireCoreAsync(owned, preferResidue, WorkerCleanupRowLimit, token);
    }

    private Task<AudienceBulkExpiryResult?> ExpireCoreAsync(IQueryable<AudienceBulkOperation> owned,
        bool preferResidue, int rowLimit, CancellationToken token) =>
        InTransactionAsync<AudienceBulkExpiryResult?>(async ct =>
        {
            var now = clock.UtcNow.ToUniversalTime();
            var rows = db.Set<AudienceBulkStagedCustomer>();
            var due = owned.Where(x => x.Status == AudienceBulkOperationStatus.Prepared && x.ExpiresAt <= now)
                .OrderBy(x => x.ExpiresAt).ThenBy(x => x.OperationId);
            var residue = owned.Where(x => x.Status == AudienceBulkOperationStatus.Expired
                    && rows.Any(r => r.OperationId == x.OperationId))
                .OrderBy(x => x.ExpiresAt).ThenBy(x => x.OperationId);
            // Alternate between logical expiry and physical cleanup in the worker.
            // Oldest deadlines first; a new stream of due operations cannot starve residue.
            var operation = preferResidue
                ? await residue.FirstOrDefaultAsync(ct) ?? await due.FirstOrDefaultAsync(ct)
                : await due.FirstOrDefaultAsync(ct) ?? await residue.FirstOrDefaultAsync(ct);
            if (operation is null) return null;
            var transitioned = operation.Status == AudienceBulkOperationStatus.Prepared;
            if (transitioned)
            {
                operation.Expire(operation.Revision, now);
                await db.SaveChangesAsync(ct);
            }

            // Exact operation FK; no membership rows or terminal receipts are touched.
            var removed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                WITH batch AS (
                    SELECT operation_id, customer_user_id
                    FROM customer_audience.audience_bulk_rows
                    WHERE operation_id = {operation.OperationId}
                    ORDER BY customer_user_id
                    LIMIT {rowLimit}
                )
                DELETE FROM customer_audience.audience_bulk_rows r
                USING batch b WHERE r.operation_id = b.operation_id AND r.customer_user_id = b.customer_user_id
                """, ct);
            if (removed < 0 || removed > rowLimit) throw Conflict();
            return new AudienceBulkExpiryResult(operation.OperationId, removed, transitioned);
        }, token);

    private IQueryable<AudienceBulkOperation> Scoped(AudienceScope scope) =>
        db.Set<AudienceBulkOperation>().Where(x => x.TenantKey == (scope.TenantId ?? "")
            && x.Market == scope.Market && x.SellerKey == (scope.SellerPartyId ?? Guid.Empty));

    // Set-based, scoped by the unique operation key. No materialized customer IDs.
    private Task<int> DeleteRowsAsync(Guid operationId, CancellationToken token) =>
        db.Set<AudienceBulkStagedCustomer>().Where(x => x.OperationId == operationId).ExecuteDeleteAsync(token);

    private async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken token)
    {
        if (db.ChangeTracker.HasChanges()) throw Error(CustomerAudienceErrorCodes.Invalid);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        try
        {
            var result = await work(token);
            await tx.CommitAsync(token);
            return result;
        }
        catch (DbUpdateConcurrencyException) { throw Conflict(); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected })
        { throw Conflict(); }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected)
        { throw Conflict(); }
        finally { db.ChangeTracker.Clear(); }
    }

    private static ContractOperationException Error(string code) => new(code);
    private static ContractOperationException Conflict() => Error(CustomerAudienceErrorCodes.Conflict);
}
