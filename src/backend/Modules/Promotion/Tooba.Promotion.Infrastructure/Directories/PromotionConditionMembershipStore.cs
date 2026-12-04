using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>
/// مسیر ذخیره‌سازی Promotion برای مجموعه‌های بزرگ. فعلاً عمداً به هیچ endpoint
/// عمومی متصل نیست تا جلسات و پذیرش مراجع مالک کامل شود.
/// </summary>
internal sealed class PromotionConditionMembershipStore(PromotionDbContext db, IClock clock, IPromotionUseCaseGuard guard)
    : IPromotionConditionMembershipStore
{
    private IQueryable<PromotionConditionMember> Members(Guid nodeId) =>
        db.Set<PromotionConditionMember>().Where(x => x.NodeId == nodeId);

    public async Task<PromotionMembershipTarget> InspectAsync(PromotionMembershipScope scope, Guid versionId,
        Guid nodeId, CancellationToken token)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var (version, node, ownerSellerId) = await LoadAsync(scope, versionId, nodeId, false, token);
        await tx.CommitAsync(token);
        return new PromotionMembershipTarget(node.MembershipReferenceFact!, node.MemberCount, version.Revision, ownerSellerId);
    }

    public async Task<PromotionMembershipPage> ReadPageAsync(PromotionMembershipScope scope, Guid versionId, Guid nodeId,
        int page, int pageSize, CancellationToken token)
    {
        if (page is < 1 or > 100000 || pageSize is < 1 or > 20) Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var (version, node, _) = await LoadAsync(scope, versionId, nodeId, false, token);
        var ids = await Members(nodeId).AsNoTracking().OrderBy(x => x.ReferenceId)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(x => x.ReferenceId).ToArrayAsync(token);
        await tx.CommitAsync(token);
        return new PromotionMembershipPage(ids, node.MemberCount, version.Revision);
    }

    public async Task<PromotionMembershipPage> ProbeAsync(PromotionMembershipScope scope, Guid versionId, Guid nodeId,
        IReadOnlyCollection<Guid> ids, CancellationToken token)
    {
        ValidateIds(ids, 20);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var (version, node, _) = await LoadAsync(scope, versionId, nodeId, false, token);
        var keys = ids.ToArray();
        var present = await Members(nodeId).AsNoTracking().Where(x => keys.Contains(x.ReferenceId))
            .OrderBy(x => x.ReferenceId).Select(x => x.ReferenceId).ToArrayAsync(token);
        await tx.CommitAsync(token);
        return new PromotionMembershipPage(present, node.MemberCount, version.Revision);
    }

    /// <summary>
    /// فقط پس از اعتبارسنجی دسته‌ای add توسط مالک مرجع فراخوانی شود.
    /// همهٔ نویسندگان آینده باید قفل Revision نسخه را پیش از تغییر عضویت بگیرند.
    /// </summary>
    public async Task<PromotionMembershipReceipt> ApplyAdmittedDeltaAsync(PromotionMembershipScope scope, Guid versionId, Guid nodeId,
        string expectedFact, Guid? expectedOwnerSellerId, long expectedRevision, IReadOnlyCollection<Guid> add, IReadOnlyCollection<Guid> remove,
        CancellationToken token)
    {
        ValidateIds(add, 200);
        ValidateIds(remove, 200);
        if (add.Count + remove.Count is < 1 or > 200 || add.Intersect(remove).Any()
            || expectedRevision < 1 || !PromotionConditionNode.IsTargetFact(expectedFact)) Invalid();

        await guard.EnsureCanMutateAsync(token);

        // This persistence boundary owns its SaveChanges; never flush another pending use case.
        if (db.ChangeTracker.HasChanges()) Invalid();
        DetachMembershipScope(versionId, nodeId);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            var (version, node, ownerSellerId) = await LoadAsync(scope, versionId, nodeId, true, token);
            if (ownerSellerId != expectedOwnerSellerId || node.MembershipReferenceFact != expectedFact)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            // UPDATE با شرط revision قدیمی؛ تا COMMIT این ردیف قفل می‌ماند.
            version.AdvanceRevision(expectedRevision, clock.UtcNow);
            await db.SaveChangesAsync(token);

            var requested = add.Concat(remove).ToArray();
            var existing = await Members(nodeId).Where(x => requested.Contains(x.ReferenceId)).ToArrayAsync(token);
            var present = existing.Select(x => x.ReferenceId).ToHashSet();
            var addRows = add.Where(id => !present.Contains(id)).Select(id => PromotionConditionMember.Create(node, id)).ToArray();
            var removeIds = remove.ToHashSet();
            var removeRows = existing.Where(x => removeIds.Contains(x.ReferenceId)).ToArray();

            node.ApplyMembershipDelta(addRows.Length, removeRows.Length);
            db.Set<PromotionConditionMember>().AddRange(addRows);
            db.Set<PromotionConditionMember>().RemoveRange(removeRows);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return new PromotionMembershipReceipt(addRows.Length, removeRows.Length, node.MemberCount, version.Revision);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally
        {
            // On failure the owned transaction is disposed without commit. Never leave
            // rolled-back revisions or member changes tracked for a subsequent save.
            DetachMembershipScope(versionId, nodeId);
        }
    }

    private void DetachMembershipScope(Guid versionId, Guid nodeId)
    {
        foreach (var entry in db.ChangeTracker.Entries<PromotionConditionMember>().Where(e => e.Entity.NodeId == nodeId).ToArray())
            entry.State = EntityState.Detached;
        foreach (var entry in db.ChangeTracker.Entries<PromotionConditionNode>().Where(e => e.Entity.NodeId == nodeId).ToArray())
            entry.State = EntityState.Detached;
        foreach (var entry in db.ChangeTracker.Entries<PromotionVersion>().Where(e => e.Entity.PromotionVersionId == versionId).ToArray())
            entry.State = EntityState.Detached;
    }

    private async Task<(PromotionVersion Version, PromotionConditionNode Node, Guid? OwnerSellerId)> LoadAsync(
        PromotionMembershipScope scope, Guid versionId, Guid nodeId, bool tracked, CancellationToken token)
    {
        IQueryable<PromotionVersion> versions = db.Set<PromotionVersion>();
        IQueryable<PromotionConditionNode> nodes = db.Set<PromotionConditionNode>();
        if (!tracked) { versions = versions.AsNoTracking(); nodes = nodes.AsNoTracking(); }
        if (scope.PromotionId == Guid.Empty || scope.SellerPartyId == Guid.Empty || versionId == Guid.Empty || nodeId == Guid.Empty) Invalid();
        var target = await (from version in versions
                            join definition in db.Promotions.AsNoTracking()
                                on version.PromotionId equals definition.PromotionId
                            where version.PromotionId == scope.PromotionId
                                && version.PromotionVersionId == versionId && version.State == "draft"
                                && definition.RuleSchemaVersion == 1
                                && (scope.SellerPartyId == null || definition.SellerPartyId == scope.SellerPartyId)
                            select new { Version = version, OwnerSellerId = definition.SellerPartyId })
            .SingleOrDefaultAsync(token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
        var node = await nodes.SingleOrDefaultAsync(x => x.PromotionVersionId == versionId
            && x.NodeId == nodeId && x.NodeKind == "predicate"
            && (x.PredicateFamily == "target" || x.PredicateFamily == "qualifying_quantity"), token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
        return (target.Version, node, target.OwnerSellerId);
    }

    private static void ValidateIds(IReadOnlyCollection<Guid> ids, int max)
    {
        if (ids is null || ids.Count > max || ids.Any(x => x == Guid.Empty) || ids.Distinct().Count() != ids.Count)
            Invalid();
    }

    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
