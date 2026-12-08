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

/// <summary>پیش‌نمایش فقط‌خواندنی با جمعیت Order و نسخه‌های خصوصی CustomerAudience.</summary>
public sealed class AudienceBulkPreviewDirectory(CustomerAudienceDbContext db, AudienceScopeGuard guard,
    IAdminCustomerSelectionSource source, IClock clock) : IAudienceBulkPreviewStore, IAudienceBulkPreparationStore
{
    /// <inheritdoc />
    public async Task<AudienceBulkPreview> PreviewAsync(PreviewAudienceBulkAssignmentQuery request, CancellationToken token)
        => (await ReadOrPrepareAsync(request, null, null, token)).Preview;

    /// <inheritdoc />
    public async Task<AudienceBulkPreparation> PrepareAsync(PreviewAudienceBulkAssignmentQuery request,
        Guid operationId, AudienceBulkPreview expected, DateTimeOffset expiresAt, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var identity = new AudienceBulkIdentity(operationId, request.Scope, request.Actor, request.Action,
            request.ReferenceId, expected.TargetRevision, expected.QueryFingerprint, expected.SelectionFingerprint, expected.MatchedCount);
        var result = await ReadOrPrepareAsync(request, identity, expiresAt, token);
        return result.Preparation ?? throw new InvalidOperationException("Missing preparation.");
    }

    private async Task<(AudienceBulkPreview Preview, AudienceBulkPreparation? Preparation)> ReadOrPrepareAsync(
        PreviewAudienceBulkAssignmentQuery request, AudienceBulkIdentity? identity, DateTimeOffset? expiresAt,
        CancellationToken token)
    {
        var kind = request.Action switch
        {
            AudienceAssignmentAction.SetLevel or AudienceAssignmentAction.ClearLevel => AudienceReferenceKind.MembershipLevel,
            AudienceAssignmentAction.AddGroup or AudienceAssignmentAction.RemoveGroup => AudienceReferenceKind.CustomerGroup,
            _ => throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid)
        };
        var scope = request.Scope;
        guard.Require(scope, kind);
        if (request.Actor == Guid.Empty || request.Filter is null
            || (request.Action == AudienceAssignmentAction.ClearLevel ? request.ReferenceId.HasValue
                : request.ReferenceId is null || request.ReferenceId == Guid.Empty)
            || db.ChangeTracker.HasChanges())
            throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);

        var population = new AdminCustomerSelectionScope(scope.SellerPartyId, scope.Market);
        AdminCustomerMatchingQuery matching;
        try { matching = source.PrepareMatchingQuery(request.Filter, population); }
        catch (GridQueryValidationException) { throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid); }
        await using var tx = await db.Database.BeginTransactionAsync(
            identity is null ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, token);
        try
        {
            if (identity is not null && matching.Fingerprint != identity.QueryFingerprint)
                throw Conflict();
            if (identity is not null)
            {
                var existing = await db.Set<AudienceBulkOperation>().AsNoTracking()
                    .SingleOrDefaultAsync(x => x.OperationId == identity.OperationId, token);
                if (existing is not null)
                {
                    existing.RequireIdentity(identity);
                    await tx.CommitAsync(token);
                    return (new(existing.MatchedCount, existing.SelectionFingerprint, existing.QueryFingerprint, existing.TargetRevision),
                        Describe(existing));
                }
            }

            var tenantKey = scope.TenantId ?? "";
            var sellerKey = scope.SellerPartyId ?? Guid.Empty;
            var target = request.ReferenceId is { } referenceId
                ? await db.Masters.AsNoTracking().SingleOrDefaultAsync(x => x.Id == referenceId
                    && x.TenantKey == tenantKey && x.Market == scope.Market && x.SellerKey == sellerKey
                    && x.Kind == kind, token) ?? throw new ContractOperationException(CustomerAudienceErrorCodes.Missing)
                : null;
            if ((request.Action is AudienceAssignmentAction.SetLevel or AudienceAssignmentAction.AddGroup)
                && target?.IsActive != true)
                throw new ContractOperationException(CustomerAudienceErrorCodes.Retired);

            AudienceBulkOperation? operation = null;
            if (identity is not null)
            {
                if (target?.Revision != identity.TargetRevision) throw Conflict();
                operation = AudienceBulkOperation.Prepare(identity, clock.UtcNow.ToUniversalTime(), expiresAt!.Value);
                db.Set<AudienceBulkOperation>().Add(operation);
                await db.SaveChangesAsync(token);
            }

            using var fingerprint = new AudienceBulkFingerprint(scope, request.Actor, request.Action,
                request.ReferenceId, target?.Revision, matching.Fingerprint);
            await OrderedSelectionBatches.ProcessAsync(
                source.ReadMatchingCustomerUserIdsAsync(matching.Query, token, population), null,
                (ids, ct) => AppendBatchAsync(ids, scope, fingerprint, operation, ct),
                () => new ContractOperationException(CustomerAudienceErrorCodes.Conflict), token);
            var result = fingerprint.Complete();
            if (operation is not null)
            {
                if (result != new AudienceBulkPreview(operation.MatchedCount, operation.SelectionFingerprint,
                    operation.QueryFingerprint, operation.TargetRevision)) throw Conflict();
                operation.RequirePrepared(operation.Revision, clock.UtcNow.ToUniversalTime());
            }
            await tx.CommitAsync(token);
            return (result, operation is null ? null : Describe(operation));
        }
        catch (DbUpdateConcurrencyException) { throw Conflict(); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected })
        { throw Conflict(); }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected)
        { throw Conflict(); }
        finally { if (identity is not null) db.ChangeTracker.Clear(); }
    }

    private async Task AppendBatchAsync(Guid[] ids, AudienceScope scope, AudienceBulkFingerprint fingerprint,
        AudienceBulkOperation? operation, CancellationToken token)
    {
        var tenantKey = scope.TenantId ?? "";
        var sellerKey = scope.SellerPartyId ?? Guid.Empty;
        var revisions = await db.Set<AudienceCustomerState>().AsNoTracking()
            .Where(x => x.TenantKey == tenantKey && x.Market == scope.Market && x.SellerKey == sellerKey
                && ids.Contains(x.CustomerUserId))
            .Select(x => new { x.CustomerUserId, x.Revision })
            .ToDictionaryAsync(x => x.CustomerUserId, x => x.Revision, token);
        foreach (var id in ids)
            fingerprint.Append(id, revisions.GetValueOrDefault(id));
        if (operation is null) return;
        // Same parameterized array/set insertion pattern as Promotion; no per-row EF tracking.
        var expected = ids.Select(id => revisions.GetValueOrDefault(id)).ToArray();
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO customer_audience.audience_bulk_rows(operation_id, customer_user_id, expected_revision)
            SELECT {operation.OperationId}, candidate.customer_user_id, candidate.expected_revision
            FROM unnest(CAST({ids} AS uuid[]), CAST({expected} AS bigint[]))
                AS candidate(customer_user_id, expected_revision)
            """, token);
        if (inserted != ids.Length) throw Conflict();
    }

    private static AudienceBulkPreparation Describe(AudienceBulkOperation operation) =>
        new(operation.OperationId, operation.Status, operation.Revision, operation.ExpiresAt, operation.MatchedCount);

    private static ContractOperationException Conflict() => new(CustomerAudienceErrorCodes.Conflict);
}
