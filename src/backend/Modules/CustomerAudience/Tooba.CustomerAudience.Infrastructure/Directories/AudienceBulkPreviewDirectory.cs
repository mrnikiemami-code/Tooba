using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Application.Assignments.Bulk;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.Order.Contracts.Admin;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

/// <summary>پیش‌نمایش فقط‌خواندنی با جمعیت Order و نسخه‌های خصوصی CustomerAudience.</summary>
public sealed class AudienceBulkPreviewDirectory(CustomerAudienceDbContext db, AudienceScopeGuard guard,
    IAdminCustomerSelectionSource source) : IAudienceBulkPreviewStore
{
    private const int BatchSize = 200;

    /// <inheritdoc />
    public async Task<AudienceBulkPreview> PreviewAsync(PreviewAudienceBulkAssignmentQuery request, CancellationToken token)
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
        var matching = source.PrepareMatchingQuery(request.Filter, population);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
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

        using var fingerprint = new AudienceBulkFingerprint(scope, request.Actor, request.Action,
            request.ReferenceId, target?.Revision, matching.Fingerprint);
        var batch = new List<Guid>(BatchSize);
        await foreach (var id in source.ReadMatchingCustomerUserIdsAsync(matching.Query, token, population)
            .WithCancellation(token))
        {
            batch.Add(id);
            if (batch.Count != BatchSize) continue;
            await AppendBatchAsync(batch.ToArray(), scope, fingerprint, token);
            batch.Clear();
        }
        if (batch.Count != 0) await AppendBatchAsync(batch.ToArray(), scope, fingerprint, token);
        var result = fingerprint.Complete();
        await tx.CommitAsync(token);
        return result;
    }

    private async Task AppendBatchAsync(Guid[] ids, AudienceScope scope, AudienceBulkFingerprint fingerprint, CancellationToken token)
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
    }
}
