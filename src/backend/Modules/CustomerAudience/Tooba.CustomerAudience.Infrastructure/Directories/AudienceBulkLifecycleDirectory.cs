using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Application.Assignments.Bulk;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

/// <summary>پایان عملیات بدون تغییر عضویت؛ حفظ هویت و رسید، حذف صرفاً ردیف‌های موقت.</summary>
public sealed class AudienceBulkLifecycleDirectory(CustomerAudienceDbContext db, AudienceScopeGuard guard, IClock clock)
    : IAudienceBulkCancellationStore, IAudienceBulkExpiryStore
{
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
        return await InTransactionAsync<AudienceBulkExpiryResult?>(async ct =>
        {
            var now = clock.UtcNow.ToUniversalTime();
            var operation = await Scoped(scope).Where(x => x.Status == AudienceBulkOperationStatus.Prepared
                    && x.ExpiresAt <= now)
                .OrderBy(x => x.ExpiresAt).ThenBy(x => x.OperationId).FirstOrDefaultAsync(ct);
            if (operation is null) return null;
            operation.Expire(operation.Revision, now);
            await db.SaveChangesAsync(ct);
            var removed = await DeleteRowsAsync(operation.OperationId, ct);
            return new AudienceBulkExpiryResult(operation.OperationId, removed);
        }, token);
    }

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
