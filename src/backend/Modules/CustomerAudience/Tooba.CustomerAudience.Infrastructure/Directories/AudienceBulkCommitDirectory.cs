using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.CustomerAudience.Application.Assignments.Bulk;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.Order.Contracts.Admin;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

/// <summary>تأیید داخلی انتخاب حجیم؛ همه تغییرهای عضویت و رسید در تراکنش مالک انجام می‌شوند.</summary>
public sealed class AudienceBulkCommitDirectory(CustomerAudienceDbContext db, AudienceScopeGuard guard,
    IAdminCustomerSelectionSource source, IClock clock, AudienceAssignmentDirectory assignments)
    : IAudienceBulkCommitStore
{
    /// <inheritdoc />
    public async Task<AudienceBulkReceipt> CommitAsync(AudienceBulkIdentity identity, long expectedRevision,
        GridQueryRequest filter, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var kind = identity.Action switch
        {
            AudienceAssignmentAction.SetLevel or AudienceAssignmentAction.ClearLevel => AudienceReferenceKind.MembershipLevel,
            AudienceAssignmentAction.AddGroup or AudienceAssignmentAction.RemoveGroup => AudienceReferenceKind.CustomerGroup,
            _ => throw Error(CustomerAudienceErrorCodes.Invalid)
        };
        var scope = identity.Scope;
        guard.Require(scope, kind);
        if (identity.OperationId == Guid.Empty || identity.Actor == Guid.Empty || expectedRevision <= 0
            || filter is null || db.ChangeTracker.HasChanges())
            throw Error(CustomerAudienceErrorCodes.Invalid);

        var population = new AdminCustomerSelectionScope(scope.SellerPartyId, scope.Market);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        try
        {
            var operation = await db.Set<AudienceBulkOperation>().SingleOrDefaultAsync(x =>
                x.OperationId == identity.OperationId && x.TenantKey == (scope.TenantId ?? "")
                && x.Market == scope.Market && x.SellerKey == (scope.SellerPartyId ?? Guid.Empty)
                && x.Actor == identity.Actor, token) ?? throw Error(CustomerAudienceErrorCodes.Missing);
            operation.RequireIdentity(identity);
            AdminCustomerMatchingQuery matching;
            try { matching = source.PrepareMatchingQuery(filter, population); }
            catch (GridQueryValidationException) { throw Error(CustomerAudienceErrorCodes.Invalid); }
            if (matching.Fingerprint != operation.QueryFingerprint) throw Conflict();

            // Unknown-outcome retry must not read or mutate customers again, even after target retirement.
            // The original prepare revision is required; a terminal revision is not a new confirmation.
            if (operation.Status == AudienceBulkOperationStatus.Committed)
            {
                if (expectedRevision != operation.Revision - 1) throw Conflict();
                var previous = operation.ReadReceipt();
                await tx.CommitAsync(token);
                return previous;
            }

            var now = clock.UtcNow.ToUniversalTime();
            operation.RequirePrepared(expectedRevision, now);
            var target = identity.ReferenceId is { } referenceId
                ? await db.Masters.AsNoTracking().SingleOrDefaultAsync(x => x.Id == referenceId
                    && x.TenantKey == (scope.TenantId ?? "") && x.Market == scope.Market
                    && x.SellerKey == (scope.SellerPartyId ?? Guid.Empty) && x.Kind == kind, token)
                    ?? throw Error(CustomerAudienceErrorCodes.Missing)
                : null;
            if (target?.Revision != operation.TargetRevision) throw Conflict();
            var adding = identity.Action is AudienceAssignmentAction.SetLevel or AudienceAssignmentAction.AddGroup;
            if (adding && target?.IsActive != true) throw Error(CustomerAudienceErrorCodes.Retired);

            var staged = db.Set<AudienceBulkStagedCustomer>().Where(x => x.OperationId == operation.OperationId);
            if (await staged.CountAsync(token) != operation.MatchedCount) throw Conflict();
            using var digest = new AudienceBulkFingerprint(scope, identity.Actor, identity.Action,
                identity.ReferenceId, operation.TargetRevision, matching.Fingerprint);
            var changed = 0;

            // Order streams the currently admitted filtered population in its own snapshot.
            // The stage and actual customer revisions are checked within our serializable snapshot.
            // No cross-module SQL or shared-snapshot guarantee is implied.
            await OrderedSelectionBatches.ProcessAsync(
                source.ReadMatchingCustomerUserIdsAsync(matching.Query, token, population), null,
                async (userIds, ct) =>
                {
                    var versions = await staged.AsNoTracking().Where(x => userIds.Contains(x.CustomerUserId))
                        .ToDictionaryAsync(x => x.CustomerUserId, x => x.ExpectedRevision, ct);
                    if (versions.Count != userIds.Length) throw Conflict();
                    var batch = new List<AudienceCustomerRevision>(userIds.Length);
                    foreach (var id in userIds)
                    {
                        if (!versions.TryGetValue(id, out var revision)) throw Conflict();
                        digest.Append(id, revision);
                        batch.Add(new(id, revision));
                    }
                    var result = await assignments.ApplyBatchAsync(scope, identity.Actor, kind,
                        identity.ReferenceId, target, adding, batch, now, ct);
                    changed = checked(changed + result.ChangedCount);
                }, Conflict, token);

            var actual = digest.Complete();
            if (actual != new AudienceBulkPreview(operation.MatchedCount, operation.SelectionFingerprint,
                operation.QueryFingerprint, operation.TargetRevision)) throw Conflict();

            // An expiry or any failure in a later batch aborts all earlier flushed changes.
            var receipt = operation.Commit(expectedRevision, changed, clock.UtcNow.ToUniversalTime());
            await db.SaveChangesAsync(token);
            if (await staged.ExecuteDeleteAsync(token) != operation.MatchedCount) throw Conflict();
            await tx.CommitAsync(token);
            return receipt;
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
