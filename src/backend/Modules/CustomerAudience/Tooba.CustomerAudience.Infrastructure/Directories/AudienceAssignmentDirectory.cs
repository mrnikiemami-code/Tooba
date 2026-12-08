using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Application.Ports;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.Order.Contracts.Admin;

namespace Tooba.CustomerAudience.Infrastructure.Directories;

/// <summary>انتساب محدود و تاریخچه در یک تراکنش خصوصی؛ پذیرش مشتری از قرارداد Order.</summary>
public sealed class AudienceAssignmentDirectory(CustomerAudienceDbContext db, AudienceScopeGuard guard,
    IAdminCustomerSelectionSource source, IClock clock, IIdGenerator ids) : IAudienceAssignmentStore, ICustomerAudienceAssignments
{
    /// <inheritdoc />
    public async Task<AudienceAssignmentReceipt> ApplyAsync(AudienceScope scope, Guid actor, AudienceAssignmentAction action,
        Guid? referenceId, IReadOnlyList<AudienceCustomerRevision> customers, CancellationToken token)
    {
        var kind = KindOf(action);
        guard.Require(scope, kind);
        if (actor == Guid.Empty || (action == AudienceAssignmentAction.ClearLevel ? referenceId.HasValue : referenceId is null || referenceId == Guid.Empty)
            || customers is null || customers.Count is < 1 or > 200) Invalid();
        var items = customers!.ToArray();
        if (items.Any(x => x is null || x.CustomerUserId == Guid.Empty || x.Revision < 0)
            || items.Select(x => x.CustomerUserId).Distinct().Count() != items.Length) Invalid();
        var userIds = items.Select(x => x.CustomerUserId).ToArray();
        await RequireCustomersAsync(scope, userIds, token);
        if (db.ChangeTracker.HasChanges()) Invalid();

        // A serializable snapshot plus state concurrency and partial unique indexes protects concurrent writes.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        try
        {
            var target = referenceId.HasValue
                ? await db.Masters.AsNoTracking().SingleOrDefaultAsync(x => x.Id == referenceId.Value
                    && x.TenantKey == (scope.TenantId ?? "") && x.Market == scope.Market
                    && x.SellerKey == (scope.SellerPartyId ?? Guid.Empty) && x.Kind == kind, token)
                    ?? throw new ContractOperationException(CustomerAudienceErrorCodes.Missing)
                : null;
            var adding = action is AudienceAssignmentAction.SetLevel or AudienceAssignmentAction.AddGroup;
            if (adding && target?.IsActive != true) throw new ContractOperationException(CustomerAudienceErrorCodes.Retired);

            var receipt = await ApplyBatchAsync(scope, actor, kind, referenceId, target, adding,
                items, clock.UtcNow.ToUniversalTime(), token);
            await tx.CommitAsync(token);
            return receipt;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ContractOperationException(CustomerAudienceErrorCodes.Conflict);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected })
        {
            throw new ContractOperationException(CustomerAudienceErrorCodes.Conflict);
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected)
        {
            throw new ContractOperationException(CustomerAudienceErrorCodes.Conflict);
        }
        finally { db.ChangeTracker.Clear(); }
    }

    // Owner-local mutation primitive. The caller owns the serializable transaction,
    // target validation, admission, and conflict translation. Never commit a batch here.
    internal async Task<AudienceAssignmentReceipt> ApplyBatchAsync(AudienceScope scope, Guid actor,
        AudienceReferenceKind kind, Guid? referenceId, AudienceMaster? target, bool adding,
        IReadOnlyList<AudienceCustomerRevision> items, DateTimeOffset now, CancellationToken token)
    {
        if (db.Database.CurrentTransaction is null || items.Count is < 1 or > 200) Invalid();
        var userIds = items.Select(x => x.CustomerUserId).ToArray();
        var states = await States(scope).Where(x => userIds.Contains(x.CustomerUserId))
            .OrderBy(x => x.CustomerUserId).ToDictionaryAsync(x => x.CustomerUserId, token);
        // Only the relevant current row per customer is loaded, never all groups.
        var periods = await Periods(scope).Where(x => userIds.Contains(x.CustomerUserId) && x.Kind == kind && x.To == null
            && (kind == AudienceReferenceKind.MembershipLevel || x.ReferenceId == referenceId))
            .ToDictionaryAsync(x => x.CustomerUserId, token);
        var starts = new List<AudienceAssignmentPeriod>();
        var receipts = new List<AudienceCustomerRevision>(items.Length);
        var changed = 0;
        foreach (var item in items.OrderBy(x => x.CustomerUserId))
        {
            var exists = states.TryGetValue(item.CustomerUserId, out var state);
            state ??= AudienceCustomerState.Create(scope, item.CustomerUserId);
            state.RequireRevision(item.Revision);
            periods.TryGetValue(item.CustomerUserId, out var current);
            var noChange = adding ? current?.ReferenceId == referenceId : current is null;
            if (!noChange)
            {
                if (!exists) db.Set<AudienceCustomerState>().Add(state);
                state.Advance(item.Revision);
                current?.End(actor, now);
                if (adding) starts.Add(AudienceAssignmentPeriod.Start(ids.NewId(), state, target!, actor, now));
                changed++;
            }
            receipts.Add(new(item.CustomerUserId, state.Revision));
        }

        // Close old periods and advance versions before inserting new periods so immediate
        // PostgreSQL unique indexes cannot see two current levels. Both saves share one transaction.
        await db.SaveChangesAsync(token);
        db.Set<AudienceAssignmentPeriod>().AddRange(starts);
        await db.SaveChangesAsync(token);
        // All batch writes are flushed, not committed. Detach only batch entities so
        // future batches do not accumulate tracked customers or detach an operation receipt.
        foreach (var state in states.Values) db.Entry(state).State = EntityState.Detached;
        foreach (var period in periods.Values) db.Entry(period).State = EntityState.Detached;
        foreach (var period in starts) db.Entry(period).State = EntityState.Detached;
        // Newly created states are not in the original lookup.
        foreach (var entry in db.ChangeTracker.Entries<AudienceCustomerState>().ToArray())
            if (userIds.Contains(entry.Entity.CustomerUserId)) entry.State = EntityState.Detached;
        return new(receipts, changed);
    }

    /// <inheritdoc />
    public async Task<AudienceAssignmentPage> ReadAsync(AudienceScope scope, Guid customerUserId, bool currentOnly,
        int page, int pageSize, CancellationToken token)
    {
        guard.Require(scope, AudienceReferenceKind.MembershipLevel);
        if (customerUserId == Guid.Empty || page is < 1 or > 100000 || pageSize is < 1 or > 20) Invalid();
        await RequireCustomersAsync(scope, [customerUserId], token);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var revision = await States(scope).AsNoTracking().Where(x => x.CustomerUserId == customerUserId)
            .Select(x => (long?)x.Revision).SingleOrDefaultAsync(token) ?? 0;
        var query = Periods(scope).AsNoTracking().Where(x => x.CustomerUserId == customerUserId);
        if (currentOnly) query = query.Where(x => x.To == null);
        var total = await query.CountAsync(token);
        var rows = await query.OrderByDescending(x => x.From).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(token);
        await tx.CommitAsync(token);
        return new(rows.Select(x => x.ToDto()).ToArray(), revision, total, page, pageSize);
    }

    private async Task RequireCustomersAsync(AudienceScope scope, Guid[] users, CancellationToken token)
    {
        var admitted = await source.ReadAdmittedUserIdsAsync(users, new AdminCustomerSelectionScope(scope.SellerPartyId, scope.Market), token);
        if (admitted.Count != users.Length || !admitted.ToHashSet().SetEquals(users))
            throw new ContractOperationException(CustomerAudienceErrorCodes.Missing);
    }

    private IQueryable<AudienceCustomerState> States(AudienceScope scope) =>
        db.Set<AudienceCustomerState>().Where(x => x.TenantKey == (scope.TenantId ?? "")
            && x.Market == scope.Market && x.SellerKey == (scope.SellerPartyId ?? Guid.Empty));

    private IQueryable<AudienceAssignmentPeriod> Periods(AudienceScope scope) =>
        db.Set<AudienceAssignmentPeriod>().Where(x => x.TenantKey == (scope.TenantId ?? "")
            && x.Market == scope.Market && x.SellerKey == (scope.SellerPartyId ?? Guid.Empty));

    private static AudienceReferenceKind KindOf(AudienceAssignmentAction action) => action switch
    {
        AudienceAssignmentAction.SetLevel or AudienceAssignmentAction.ClearLevel => AudienceReferenceKind.MembershipLevel,
        AudienceAssignmentAction.AddGroup or AudienceAssignmentAction.RemoveGroup => AudienceReferenceKind.CustomerGroup,
        _ => throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid)
    };

    private static void Invalid() => throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);
}
