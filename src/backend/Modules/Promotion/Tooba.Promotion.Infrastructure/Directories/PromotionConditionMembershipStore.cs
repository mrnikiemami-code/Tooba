using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>
/// Promotion-owned normalized selection storage. The browser sees only <=20 IDs per page;
/// edit sessions store sparse overrides and never clone the base set.
/// </summary>
internal sealed class PromotionConditionMembershipStore(PromotionDbContext db, IClock clock, IIdGenerator ids,
    IPromotionUseCaseGuard guard, IPromotionDirectReferenceAdmission admission) : IPromotionConditionMembershipStore
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(2);

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionMembershipTarget> InspectAsync(PromotionMembershipScope scope, Guid versionId,
        Guid selectionSetId, CancellationToken token)
    {
        var context = await LoadContextAsync(scope, versionId, selectionSetId, false, token);
        return new(selectionSetId, context.Set.ReferenceKind, context.Set.MemberCount,
            context.Version.Revision, context.Set.Revision, context.Set.MaximumMembers, context.OwnerSellerId);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionMembershipPage> ReadPageAsync(PromotionMembershipScope scope, Guid versionId,
        Guid selectionSetId, Guid? afterReferenceId, int pageSize, CancellationToken token)
    {
        if (pageSize is < 1 or > 20 || selectionSetId == Guid.Empty) Invalid();
        var context = await LoadContextAsync(scope, versionId, selectionSetId, false, token);
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT m.reference_id AS "Value"
            FROM promotion.promotion_condition_members AS m
            WHERE m.selection_set_id = {selectionSetId}
              AND ({afterReferenceId} IS NULL OR m.reference_id > {afterReferenceId})
            ORDER BY m.reference_id
            LIMIT {pageSize + 1}
            """).ToArrayAsync(token);
        var hasMore = ids.Length > pageSize;
        var page = ids.Take(pageSize).ToArray();
        return new(page, context.Set.MemberCount, context.Set.Revision, hasMore && page.Length > 0 ? page[^1] : null);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionMembershipPage> ProbeAsync(PromotionMembershipScope scope, Guid versionId,
        Guid selectionSetId, IReadOnlyCollection<Guid> ids, CancellationToken token)
    {
        ValidateIds(ids, 20);
        var context = await LoadContextAsync(scope, versionId, selectionSetId, false, token);
        var keys = ids.ToArray();
        var present = await db.Set<PromotionConditionMember>().AsNoTracking()
            .Where(x => x.SelectionSetId == selectionSetId && keys.Contains(x.ReferenceId))
            .OrderBy(x => x.ReferenceId).Select(x => x.ReferenceId).ToArrayAsync(token);
        return new(present, context.Set.MemberCount, context.Set.Revision, null);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionSelectionEditSessionSnapshot> BeginEditAsync(PromotionMembershipScope scope,
        Guid versionId, Guid selectionSetId, long expectedVersionRevision, long expectedSetRevision, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges() || expectedVersionRevision < 1 || expectedSetRevision < 1) Invalid();

        // Bounded opportunistic cleanup is scoped to the current tenant/edition database.
        await CleanupExpiredAsync(clock.UtcNow, 100, token);
        var context = await LoadContextAsync(scope, versionId, selectionSetId, false, token);
        if (context.Version.Revision != expectedVersionRevision || context.Set.Revision != expectedSetRevision)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);

        var session = PromotionSelectionEditSession.Create(ids.NewId(), context.Set,
            context.Version.Revision, clock.UtcNow, SessionLifetime);
        db.Set<PromotionSelectionEditSession>().Add(session);
        await db.SaveChangesAsync(token);
        var snapshot = ToSnapshot(session);
        db.Entry(session).State = EntityState.Detached;
        return snapshot;
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionSelectionEditSessionSnapshot> GetEditSessionAsync(PromotionMembershipScope scope,
        Guid sessionId, CancellationToken token)
    {
        var session = await LoadActiveSessionAsync(scope, sessionId, token);
        return ToSnapshot(session.Session);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionSelectionEditPage> ReadEditPageAsync(PromotionMembershipScope scope,
        Guid sessionId, Guid? afterReferenceId, int pageSize, CancellationToken token)
    {
        if (pageSize is < 1 or > 20) Invalid();
        var context = await LoadActiveSessionAsync(scope, sessionId, token);
        var setId = context.Set.SelectionSetId;
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT effective.reference_id AS "Value"
            FROM (
                SELECT m.reference_id
                FROM promotion.promotion_condition_members AS m
                WHERE m.selection_set_id = {setId}
                  AND ({afterReferenceId} IS NULL OR m.reference_id > {afterReferenceId})
                  AND NOT EXISTS (
                      SELECT 1 FROM promotion.promotion_selection_edit_members AS d
                      WHERE d.session_id = {sessionId}
                        AND d.reference_id = m.reference_id
                        AND d.is_selected = FALSE
                  )
                UNION ALL
                SELECT d.reference_id
                FROM promotion.promotion_selection_edit_members AS d
                WHERE d.session_id = {sessionId}
                  AND d.is_selected = TRUE
                  AND ({afterReferenceId} IS NULL OR d.reference_id > {afterReferenceId})
                  AND NOT EXISTS (
                      SELECT 1 FROM promotion.promotion_condition_members AS m
                      WHERE m.selection_set_id = {setId}
                        AND m.reference_id = d.reference_id
                  )
            ) AS effective
            ORDER BY effective.reference_id
            LIMIT {pageSize + 1}
            """).ToArrayAsync(token);
        var hasMore = ids.Length > pageSize;
        var page = ids.Take(pageSize).ToArray();
        return new(page, context.Session.MemberCount, context.Session.Revision,
            hasMore && page.Length > 0 ? page[^1] : null);
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<IReadOnlyList<Guid>> ProbeEditAsync(PromotionMembershipScope scope, Guid sessionId,
        IReadOnlyCollection<Guid> ids, CancellationToken token)
    {
        ValidateIds(ids, 20);
        var context = await LoadActiveSessionAsync(scope, sessionId, token);
        var keys = ids.ToArray();
        var baseIds = await db.Set<PromotionConditionMember>().AsNoTracking()
            .Where(x => x.SelectionSetId == context.Set.SelectionSetId && keys.Contains(x.ReferenceId))
            .Select(x => x.ReferenceId).ToArrayAsync(token);
        var overrides = await db.Set<PromotionSelectionEditMember>().AsNoTracking()
            .Where(x => x.SessionId == sessionId && keys.Contains(x.ReferenceId))
            .ToDictionaryAsync(x => x.ReferenceId, x => x.IsSelected, token);
        var baseSet = baseIds.ToHashSet();
        return keys.Where(id => overrides.TryGetValue(id, out var selected) ? selected : baseSet.Contains(id))
            .OrderBy(x => x).ToArray();
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionSelectionEditSessionSnapshot> ApplyEditDeltaAsync(PromotionMembershipScope scope,
        Guid sessionId, long expectedSessionRevision, string locale, IReadOnlyCollection<Guid> add,
        IReadOnlyCollection<Guid> remove, CancellationToken token)
    {
        ValidateIds(add, 200);
        ValidateIds(remove, 200);
        if (add.Count + remove.Count is < 1 or > 200 || add.Intersect(remove).Any()
            || expectedSessionRevision < 1 || string.IsNullOrWhiteSpace(locale) || locale.Length > 32) Invalid();
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        PromotionSelectionEditSession? session = null;
        PromotionConditionSelectionSet? set = null;
        PromotionVersion? version = null;
        PromotionConditionNode? node = null;
        try
        {
            session = await LockSessionAsync(sessionId, token);
            if (!session.IsActiveAt(clock.UtcNow) || session.Revision != expectedSessionRevision)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            (set, version, node, var ownerSellerId) = await LoadEditContextAsync(scope, session, true, token);
            EnsureBaseRevision(session, version, set);

            if (add.Count > 0)
                await admission.RequireEligibleAsync(set.ReferenceKind, locale, ownerSellerId, add, token);

            var keys = add.Concat(remove).ToArray();
            var baseIds = await db.Set<PromotionConditionMember>()
                .Where(x => x.SelectionSetId == set.SelectionSetId && keys.Contains(x.ReferenceId))
                .Select(x => x.ReferenceId).ToArrayAsync(token);
            var baseSet = baseIds.ToHashSet();
            var staged = await db.Set<PromotionSelectionEditMember>()
                .Where(x => x.SessionId == sessionId && keys.Contains(x.ReferenceId)).ToListAsync(token);
            var stagedById = staged.ToDictionary(x => x.ReferenceId);
            var addSet = add.ToHashSet();
            var added = 0;
            var removed = 0;

            foreach (var id in keys)
            {
                var inBase = baseSet.Contains(id);
                var current = stagedById.TryGetValue(id, out var prior) ? prior.IsSelected : inBase;
                var desired = addSet.Contains(id);
                if (desired != current)
                {
                    if (desired) added++;
                    else removed++;
                }

                if (desired == inBase)
                {
                    if (prior is not null) db.Set<PromotionSelectionEditMember>().Remove(prior);
                }
                else if (prior is null)
                {
                    var row = PromotionSelectionEditMember.Create(sessionId, id, desired);
                    db.Set<PromotionSelectionEditMember>().Add(row);
                }
                else
                {
                    prior.SetSelected(desired);
                }
            }

            session.ApplyDelta(expectedSessionRevision, added, removed, clock.UtcNow);
            if (session.MemberCount > set.MaximumMembers
                || (node.IsDirectTarget && node.IsSingleton && session.MemberCount > 1))
                Invalid();

            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            var snapshot = ToSnapshot(session);
            DetachTracked(session, set, version, node, sessionId);
            return snapshot;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally
        {
            DetachTracked(session, set, version, node, sessionId);
        }
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionMembershipReceipt> ConfirmEditAsync(PromotionMembershipScope scope,
        Guid sessionId, long expectedSessionRevision, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges() || expectedSessionRevision < 1) Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        PromotionSelectionEditSession? session = null;
        PromotionConditionSelectionSet? set = null;
        PromotionVersion? version = null;
        PromotionConditionNode? node = null;
        try
        {
            session = await LockSessionAsync(sessionId, token);
            if (!session.IsActiveAt(clock.UtcNow) || session.Revision != expectedSessionRevision)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            (set, version, node, _) = await LoadEditContextAsync(scope, session, true, token);
            EnsureBaseRevision(session, version, set);
            // A standalone committed scope edit cannot bypass the workspace product population proof.
            if (await db.Set<PromotionConditionNode>().AsNoTracking().AnyAsync(x =>
                x.PromotionVersionId == version.PromotionVersionId
                && (x.PredicateFamily == PromotionConditionNode.ProductQuantityFamily
                    || x.PredicateFamily == PromotionConditionNode.SalePriceFamily
                    || x.PredicateFamily == PromotionConditionNode.BundleRevisionFamily), token)) Invalid();

            var added = await db.Database.SqlQuery<int>($"""
                SELECT count(*)::integer AS "Value"
                FROM promotion.promotion_selection_edit_members
                WHERE session_id = {sessionId} AND is_selected = TRUE
                """).SingleAsync(token);
            var removed = await db.Database.SqlQuery<int>($"""
                SELECT count(*)::integer AS "Value"
                FROM promotion.promotion_selection_edit_members
                WHERE session_id = {sessionId} AND is_selected = FALSE
                """).SingleAsync(token);
            if (session.MemberCount != set.MemberCount - removed + added
                || session.MemberCount > set.MaximumMembers
                || (node.IsDirectTarget && node.IsSingleton && session.MemberCount > 1))
                Invalid();

            version.AdvanceRevision(session.BaseVersionRevision, clock.UtcNow);
            await db.SaveChangesAsync(token); // Acquire the version concurrency lock before applying the set.
            set.ApplyDelta(session.BaseSetRevision, added, removed);
            node.ApplyMembershipDelta(added, removed);
            session.Confirm(expectedSessionRevision, session.BaseVersionRevision, session.BaseSetRevision, clock.UtcNow);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO promotion.promotion_condition_members(selection_set_id, reference_id)
                SELECT {set.SelectionSetId}, d.reference_id
                FROM promotion.promotion_selection_edit_members d
                WHERE d.session_id = {sessionId} AND d.is_selected = TRUE
                """, token);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM promotion.promotion_condition_members m
                USING promotion.promotion_selection_edit_members d
                WHERE d.session_id = {sessionId}
                  AND d.is_selected = FALSE
                  AND m.selection_set_id = {set.SelectionSetId}
                  AND m.reference_id = d.reference_id
                """, token);
            await db.Set<PromotionSelectionEditMember>().Where(x => x.SessionId == sessionId).ExecuteDeleteAsync(token);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            var receipt = new PromotionMembershipReceipt(added, removed, set.MemberCount, version.Revision, set.Revision);
            DetachTracked(session, set, version, node, sessionId);
            return receipt;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally
        {
            DetachTracked(session, set, version, node, sessionId);
        }
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<PromotionSelectionEditSessionSnapshot> CancelEditAsync(PromotionMembershipScope scope,
        Guid sessionId, long expectedSessionRevision, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges() || expectedSessionRevision < 1) Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        PromotionSelectionEditSession? session = null;
        try
        {
            session = await LockSessionAsync(sessionId, token);
            var context = await LoadEditContextAsync(scope, session, true, token);
            if (session.State == "cancelled")
            {
                await tx.CommitAsync(token);
                var repeated = ToSnapshot(session);
                DetachTracked(session, context.Set, context.Version, context.Node, sessionId);
                return repeated;
            }
            if (!session.IsActiveAt(clock.UtcNow) || session.Revision != expectedSessionRevision)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            session.Cancel(expectedSessionRevision, clock.UtcNow);
            await db.Set<PromotionSelectionEditMember>().Where(x => x.SessionId == sessionId).ExecuteDeleteAsync(token);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            var snapshot = ToSnapshot(session);
            DetachTracked(session, context.Set, context.Version, context.Node, sessionId);
            return snapshot;
        }
        finally
        {
            if (session is not null) DetachTracked(session, null, null, null, sessionId);
        }
    }

/// <summary>Promotion infrastructure public member.</summary>
    public async Task<int> CleanupExpiredAsync(DateTimeOffset now, int batchSize, CancellationToken token)
    {
        if (batchSize is < 1 or > 1000) Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT session_id AS "Value"
            FROM promotion.promotion_selection_edit_sessions
            WHERE state = 'editing' AND expires_at <= {now}
            ORDER BY expires_at, session_id
            LIMIT {batchSize}
            FOR UPDATE SKIP LOCKED
            """).ToArrayAsync(token);
        if (ids.Length == 0)
        {
            await tx.CommitAsync(token);
            return 0;
        }
        await db.Set<PromotionSelectionEditMember>().Where(x => ids.Contains(x.SessionId)).ExecuteDeleteAsync(token);
        await db.Set<PromotionSelectionEditSession>().Where(x => ids.Contains(x.SessionId))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.State, "expired")
                .SetProperty(x => x.ClosedAt, now), token);
        await tx.CommitAsync(token);
        return ids.Length;
    }

    private async Task<(PromotionConditionSelectionSet Set, PromotionVersion Version,
        PromotionConditionNode Node, Guid? OwnerSellerId)> LoadContextAsync(PromotionMembershipScope scope,
        Guid versionId, Guid selectionSetId, bool tracked, CancellationToken token)
    {
        ValidateScope(scope, versionId, selectionSetId);
        IQueryable<PromotionConditionSelectionSet> sets = db.Set<PromotionConditionSelectionSet>();
        IQueryable<PromotionVersion> versions = db.Set<PromotionVersion>();
        IQueryable<PromotionConditionNode> nodes = db.Set<PromotionConditionNode>();
        if (!tracked) { sets = sets.AsNoTracking(); versions = versions.AsNoTracking(); nodes = nodes.AsNoTracking(); }
        var result = await (from set in sets
                            join version in versions on set.PromotionVersionId equals version.PromotionVersionId
                            join node in nodes on set.NodeId equals node.NodeId
                            join promotion in db.Promotions.AsNoTracking() on version.PromotionId equals promotion.PromotionId
                            where set.SelectionSetId == selectionSetId
                                && version.PromotionVersionId == versionId && version.State == "draft"
                                && version.PromotionId == scope.PromotionId
                                && promotion.RuleSchemaVersion == 1
                                && (scope.SellerPartyId == null || promotion.SellerPartyId == scope.SellerPartyId)
                                && node.PromotionVersionId == versionId && node.NodeKind == "predicate"
                                && (node.PredicateFamily == "target" || node.PredicateFamily == "qualifying_quantity")
                            select new { Set = set, Version = version, Node = node, Owner = promotion.SellerPartyId })
            .SingleOrDefaultAsync(token) ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
        if (result.Set.ReferenceKind != result.Node.MembershipReferenceFact)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return (result.Set, result.Version, result.Node, result.Owner);
    }

    private async Task<(PromotionSelectionEditSession Session, PromotionConditionSelectionSet Set,
        PromotionVersion Version, PromotionConditionNode Node, Guid? OwnerSellerId)> LoadActiveSessionAsync(
        PromotionMembershipScope scope, Guid sessionId, CancellationToken token)
    {
        ValidateScope(scope);
        if (sessionId == Guid.Empty) Invalid();
        var now = clock.UtcNow;
        var result = await (from session in db.Set<PromotionSelectionEditSession>().AsNoTracking()
                            join set in db.Set<PromotionConditionSelectionSet>().AsNoTracking()
                                on session.SelectionSetId equals set.SelectionSetId
                            join version in db.Set<PromotionVersion>().AsNoTracking()
                                on set.PromotionVersionId equals version.PromotionVersionId
                            join node in db.Set<PromotionConditionNode>().AsNoTracking()
                                on set.NodeId equals node.NodeId
                            join promotion in db.Promotions.AsNoTracking()
                                on version.PromotionId equals promotion.PromotionId
                            where session.SessionId == sessionId && session.State == "editing"
                                && session.ExpiresAt > now && version.State == "draft"
                                && promotion.PromotionId == scope.PromotionId
                                && (scope.SellerPartyId == null || promotion.SellerPartyId == scope.SellerPartyId)
                                && node.PromotionVersionId == version.PromotionVersionId
                                && node.NodeKind == "predicate"
                                && (node.PredicateFamily == "target" || node.PredicateFamily == "qualifying_quantity")
                            select new { Session = session, Set = set, Version = version, Node = node, Owner = promotion.SellerPartyId })
            .SingleOrDefaultAsync(token) ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
        if (result.Set.ReferenceKind != result.Node.MembershipReferenceFact)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        EnsureBaseRevision(result.Session, result.Version, result.Set);
        return (result.Session, result.Set, result.Version, result.Node, result.Owner);
    }

    private async Task<(PromotionConditionSelectionSet Set, PromotionVersion Version,
        PromotionConditionNode Node, Guid? OwnerSellerId)> LoadEditContextAsync(PromotionMembershipScope scope,
        PromotionSelectionEditSession session, bool tracked, CancellationToken token)
    {
        IQueryable<PromotionConditionSelectionSet> sets = db.Set<PromotionConditionSelectionSet>();
        IQueryable<PromotionVersion> versions = db.Set<PromotionVersion>();
        IQueryable<PromotionConditionNode> nodes = db.Set<PromotionConditionNode>();
        if (!tracked) { sets = sets.AsNoTracking(); versions = versions.AsNoTracking(); nodes = nodes.AsNoTracking(); }
        var result = await (from set in sets
                            join version in versions on set.PromotionVersionId equals version.PromotionVersionId
                            join node in nodes on set.NodeId equals node.NodeId
                            join promotion in db.Promotions.AsNoTracking() on version.PromotionId equals promotion.PromotionId
                            where set.SelectionSetId == session.SelectionSetId
                                && version.State == "draft" && version.PromotionId == scope.PromotionId
                                && promotion.RuleSchemaVersion == 1
                                && (scope.SellerPartyId == null || promotion.SellerPartyId == scope.SellerPartyId)
                                && node.PromotionVersionId == version.PromotionVersionId
                                && node.NodeKind == "predicate"
                                && (node.PredicateFamily == "target" || node.PredicateFamily == "qualifying_quantity")
                            select new { Set = set, Version = version, Node = node, Owner = promotion.SellerPartyId })
            .SingleOrDefaultAsync(token) ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
        if (result.Set.ReferenceKind != result.Node.MembershipReferenceFact)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return (result.Set, result.Version, result.Node, result.Owner);
    }

    private async Task<PromotionSelectionEditSession> LockSessionAsync(Guid sessionId, CancellationToken token)
    {
        if (sessionId == Guid.Empty) Invalid();
        return await db.Set<PromotionSelectionEditSession>()
            .FromSqlInterpolated($"""
                SELECT * FROM promotion.promotion_selection_edit_sessions
                WHERE session_id = {sessionId}
                FOR UPDATE
                """).SingleOrDefaultAsync(token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
    }

    private static void EnsureBaseRevision(PromotionSelectionEditSession session,
        PromotionVersion version, PromotionConditionSelectionSet set)
    {
        if (session.BaseVersionRevision != version.Revision || session.BaseSetRevision != set.Revision)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
    }

    private static PromotionSelectionEditSessionSnapshot ToSnapshot(PromotionSelectionEditSession x) =>
        new(x.SessionId, x.SelectionSetId, x.BaseVersionRevision, x.BaseSetRevision, x.Revision,
            x.MemberCount, x.State, x.CreatedAt, x.ExpiresAt, x.ClosedAt);

    private void DetachTracked(PromotionSelectionEditSession? session, PromotionConditionSelectionSet? set,
        PromotionVersion? version, PromotionConditionNode? node, Guid sessionId)
    {
        var selectionSetId = session?.SelectionSetId ?? set?.SelectionSetId;
        var trackedSet = set ?? (selectionSetId is Guid sid
            ? db.ChangeTracker.Entries<PromotionConditionSelectionSet>()
                .FirstOrDefault(x => x.Entity.SelectionSetId == sid)?.Entity
            : null);
        if (session is not null) db.Entry(session).State = EntityState.Detached;
        if (trackedSet is not null) db.Entry(trackedSet).State = EntityState.Detached;
        var versionId = version?.PromotionVersionId ?? trackedSet?.PromotionVersionId;
        var nodeId = node?.NodeId ?? trackedSet?.NodeId;
        if (version is not null) db.Entry(version).State = EntityState.Detached;
        else if (versionId is Guid vid)
        {
            foreach (var entry in db.ChangeTracker.Entries<PromotionVersion>()
                .Where(x => x.Entity.PromotionVersionId == vid).ToArray())
                entry.State = EntityState.Detached;
        }
        if (node is not null) db.Entry(node).State = EntityState.Detached;
        else if (nodeId is Guid nid)
        {
            foreach (var entry in db.ChangeTracker.Entries<PromotionConditionNode>()
                .Where(x => x.Entity.NodeId == nid).ToArray())
                entry.State = EntityState.Detached;
        }
        foreach (var entry in db.ChangeTracker.Entries<PromotionSelectionEditMember>()
            .Where(x => x.Entity.SessionId == sessionId).ToArray())
            entry.State = EntityState.Detached;
    }

    private static void ValidateScope(PromotionMembershipScope scope)
    {
        if (scope.PromotionId == Guid.Empty || scope.SellerPartyId == Guid.Empty) Invalid();
    }

    private static void ValidateScope(PromotionMembershipScope scope, Guid versionId, Guid selectionSetId)
    {
        ValidateScope(scope);
        if (versionId == Guid.Empty || selectionSetId == Guid.Empty) Invalid();
    }

    private static void ValidateIds(IReadOnlyCollection<Guid> ids, int max)
    {
        if (ids is null || ids.Count > max || ids.Any(x => x == Guid.Empty) || ids.Distinct().Count() != ids.Count)
            Invalid();
    }

    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
