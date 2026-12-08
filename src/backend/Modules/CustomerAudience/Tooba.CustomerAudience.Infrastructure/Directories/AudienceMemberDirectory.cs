using System.Data;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.CustomerAudience.Application.Assignments.Ports;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.Order.Contracts.Admin;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

/// <summary>صفحه اعضای جاری با تقاطع محدود حافظه و جمعیت مجاز Order؛ بدون join بین ماژول‌ها.</summary>
public sealed class AudienceMemberDirectory(CustomerAudienceDbContext db, AudienceScopeGuard guard,
    IAdminCustomerSelectionSource source) : IAudienceMemberDirectory
{
    public async Task<AudienceMemberPage> ListAsync(AudienceScope scope, AudienceReferenceKind kind, Guid referenceId,
        string? search, int page, int pageSize, CancellationToken token)
    {
        guard.Require(scope, kind);
        if (referenceId == Guid.Empty || page is < 1 or > 100000 || pageSize is < 1 or > 20 || search?.Length > 128)
            throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);

        var population = new AdminCustomerSelectionScope(scope.SellerPartyId, scope.Market);
        AdminCustomerMatchingQuery matching;
        try { matching = source.PrepareMatchingQuery(new GridQueryRequest(page, pageSize, search, [], []), population); }
        catch (GridQueryValidationException) { throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid); }
        var tenant = scope.TenantId ?? "";
        var seller = scope.SellerPartyId ?? Guid.Empty;

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        // Retired masters remain readable for management/history, not executable eligibility.
        var master = await db.Masters.AsNoTracking()
            .Where(x => x.Id == referenceId && x.Kind == kind && x.TenantKey == tenant
                && x.Market == scope.Market && x.SellerKey == seller)
            .Select(x => new { x.IsActive, x.Revision }).SingleOrDefaultAsync(token)
            ?? throw new ContractOperationException(CustomerAudienceErrorCodes.Missing);

        var current = db.Set<AudienceAssignmentPeriod>().AsNoTracking()
            .Where(x => x.ReferenceId == referenceId && x.Kind == kind && x.TenantKey == tenant
                && x.Market == scope.Market && x.SellerKey == seller && x.To == null);
        var window = new List<Guid>(pageSize);
        var offset = (long)(page - 1) * pageSize;
        var seen = 0;
        // Order consumes owned ID batches under its own repeatable-read snapshot. Count only the
        // admitted/search-matching intersection, not private raw assignments or global customers.
        var matches = source.ReadMatchingSelectedUserIdsAsync(matching.Query, population,
            StreamMembersAsync(current, token), token);
        var total = await OrderedSelectionBatches.ProcessAsync(matches, null, (ids, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            foreach (var id in ids)
            {
                if (seen >= offset && window.Count < pageSize) window.Add(id);
                seen++;
            }
            return Task.CompletedTask;
        }, Conflict, token);

        // The owned stream has completed before querying this DbContext again.
        var keys = window.ToArray();
        var periods = await current.Where(x => keys.Contains(x.CustomerUserId))
            .Select(x => new { x.CustomerUserId, x.From }).ToDictionaryAsync(x => x.CustomerUserId, token);
        var revisions = await db.Set<AudienceCustomerState>().AsNoTracking()
            .Where(x => x.TenantKey == tenant && x.Market == scope.Market && x.SellerKey == seller
                && keys.Contains(x.CustomerUserId))
            .ToDictionaryAsync(x => x.CustomerUserId, x => x.Revision, token);
        IReadOnlyList<AdminCustomerSelectionCandidate> hydrated = keys.Length == 0
            ? [] : await source.ReadByUserIdsAsync(keys, token, population);
        var names = hydrated.ToDictionary(x => x.CustomerUserId, x => x.DisplayName);
        if (periods.Count != keys.Length || revisions.Count != keys.Length || names.Count != keys.Length
            || keys.Any(id => !periods.ContainsKey(id) || !revisions.ContainsKey(id) || !names.ContainsKey(id)))
            throw Conflict();
        var rows = keys.Select(id => new AudienceMember(id, names[id], revisions[id], periods[id].From)).ToArray();
        await tx.CommitAsync(token);
        return new(rows, total, page, pageSize, master.IsActive, master.Revision);
    }

    private static async IAsyncEnumerable<Guid[]> StreamMembersAsync(IQueryable<AudienceAssignmentPeriod> current,
        [EnumeratorCancellation] CancellationToken token)
    {
        var batch = new List<Guid>(OrderedSelectionBatches.BatchSize);
        await foreach (var id in current.OrderBy(x => x.CustomerUserId).Select(x => x.CustomerUserId)
            .AsAsyncEnumerable().WithCancellation(token))
        {
            batch.Add(id);
            if (batch.Count != OrderedSelectionBatches.BatchSize) continue;
            yield return batch.ToArray();
            batch.Clear();
        }
        if (batch.Count != 0) yield return batch.ToArray();
    }

    private static ContractOperationException Conflict() => new(CustomerAudienceErrorCodes.Conflict);
}
