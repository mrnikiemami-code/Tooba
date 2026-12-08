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
    // For small references, bounded selected-ID lookups avoid scanning the whole Order population.
    // For large references, one ordered stream from each owner avoids thousands of round trips.
    private const int SmallReferenceLimit = 2000;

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
        // Count only the authorized/search-matching intersection. An inexpensive capped probe
        // picks the small-reference path without counting or materializing all owner rows.
        var small = await current.Select(x => x.CustomerUserId).Take(SmallReferenceLimit + 1).CountAsync(token)
            <= SmallReferenceLimit;
        var matches = small
            ? source.ReadMatchingSelectedUserIdsAsync(matching.Query, population, StreamMembersAsync(current, token), token)
            : IntersectOrderedAsync(current.OrderBy(x => x.CustomerUserId).Select(x => x.CustomerUserId).AsAsyncEnumerable(),
                source.ReadMatchingCustomerUserIdsAsync(matching.Query, token, population), token);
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

    // Two separately owned repeatable-read streams; no cross-module SQL and no large ID array.
    // Both streams are contractually ascending. Reject divergence instead of returning a false total.
    private static async IAsyncEnumerable<Guid> IntersectOrderedAsync(IAsyncEnumerable<Guid> members,
        IAsyncEnumerable<Guid> admitted, [EnumeratorCancellation] CancellationToken token)
    {
        await using var left = members.GetAsyncEnumerator(token);
        await using var right = admitted.GetAsyncEnumerator(token);
        Guid? previousLeft = null, previousRight = null;
        async ValueTask<bool> Next(IAsyncEnumerator<Guid> reader, bool member)
        {
            if (!await reader.MoveNextAsync()) return false;
            var previous = member ? previousLeft : previousRight;
            if (reader.Current == Guid.Empty || (previous.HasValue && previous.Value.CompareTo(reader.Current) >= 0))
                throw Conflict();
            if (member) previousLeft = reader.Current; else previousRight = reader.Current;
            return true;
        }

        var l = await Next(left, true);
        var r = await Next(right, false);
        while (l && r)
        {
            token.ThrowIfCancellationRequested();
            var order = left.Current.CompareTo(right.Current);
            if (order == 0) yield return left.Current;
            if (order <= 0) l = await Next(left, true);
            if (order >= 0) r = await Next(right, false);
        }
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
