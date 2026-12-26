using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.Admin;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignCustomerEditStore
{
    /// <summary>Stages a bounded explicit delta, using actual affected rows rather than requested counts.</summary>
    public Task<CampaignCustomerDeltaReceipt> ApplyDeltaAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant,
        Guid sessionId, Guid operationId, long expectedRevision, IReadOnlyCollection<Guid> add, IReadOnlyCollection<Guid> remove, CancellationToken token)
    {
        var ids = CampaignCustomerDeltaPolicy.Validate(add, remove);
        return MutateSelectionAsync(scope, grant, sessionId, operationId, expectedRevision, "delta",
            CampaignCustomerMutationFingerprint.Create("delta", ids.Add, ids.Remove), ids.Add.Length, async (session, ct) =>
        {
            await RequireAdmittedAsync(grant, ids.Add.Concat(ids.Remove).ToArray(), ct);
            var removed = ids.Remove.Length == 0 ? 0 : await StageRemovalBatchAsync(session, ids.Remove, ct);
            var added = ids.Add.Length == 0 ? 0 : await StageMatchingBatchAsync(session, ids.Add, ct);
            return (added, removed);
        }, token);
    }

    /// <summary>Clears the staged effective set, preserving committed membership until confirmation.</summary>
    public Task<CampaignCustomerDeltaReceipt> ClearAsync(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant,
        Guid sessionId, Guid operationId, long expectedRevision, CancellationToken token) =>
        MutateSelectionAsync(scope, grant, sessionId, operationId, expectedRevision, "clear",
            CampaignCustomerMutationFingerprint.Create("clear", [], []), 0, async (session, ct) =>
        {
            // Restricted callers must have authority over every effective member before a global clear.
            // The check uses a single ordered stream and adaptive admission, never a full in-memory list.
            if (grant.SellerPartyId is not null || grant.Market is not null)
                await RequireWholeEffectiveSelectionAdmittedAsync(session, grant, ct);
            var removedAdditions = await db.Set<CampaignCustomerEditMember>()
                .Where(x => x.SessionId == session.SessionId && x.IsSelected).ExecuteDeleteAsync(ct);
            var removedBase = await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO promotion.campaign_customer_edit_members(session_id, customer_user_id, is_selected)
                SELECT {session.SessionId}, m.customer_user_id, FALSE
                FROM promotion.campaign_customer_selection_members m
                WHERE m.selection_set_id = {session.SelectionSetId}
                ON CONFLICT (session_id, customer_user_id) DO NOTHING
                """, ct);
            if ((long)removedAdditions + removedBase != session.MemberCount) Conflict();
            return (0, session.MemberCount);
        }, token);

    private async Task<CampaignCustomerDeltaReceipt> MutateSelectionAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, Guid sessionId, Guid operationId, long expectedRevision,
        string kind, string fingerprint, int requestedAdd, Func<CampaignCustomerEditSession, CancellationToken, Task<(int Added, int Removed)>> stage, CancellationToken token)
    {
        Validate(scope, sessionId);
        CampaignCustomerDirectoryGrantPolicy.Require(scope, grant);
        if (operationId == Guid.Empty || expectedRevision < 1) Invalid();
        await guard.EnsureCanMutateAsync(token);
        EnsureClean();
        await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.ReadCommitted, token);
        var campaign = await RequireCampaignAsync(scope, true, token);
        RequireCampaignScope(scope, grant, campaign);
        var session = await RequireBoundSessionAsync(scope, grant, sessionId, token);
        var prior = await db.Set<CampaignCustomerMatchingOperation>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.SessionId == sessionId && x.OperationId == operationId, token);
        if (prior is not null)
        {
            prior.RequireReplay(fingerprint, expectedRevision, requestedAdd, kind);
            await tx.CommitAsync(token);
            return new CampaignCustomerDeltaReceipt(MatchingReceipt(session, prior).Session, prior.AddedCount, prior.RemovedCount);
        }
        if (!session.IsActiveAt(clock.UtcNow) || session.Revision != expectedRevision) Conflict();
        var set = await ReadSetAsync(campaign.CampaignId, session.Side, session.CriterionId, token);
        session.RequireBase(campaign, set);
        // The revision-bound, authorized temporary session can stage a not-yet-saved criterion.
        await RequireDirectCriterionAsync(campaign.CampaignId, session.Side, session.CriterionId, token,
            campaign.Status == CampaignStatuses.Draft && set is null && session.BaseSetRevision == 0);
        var delta = await stage(session, token);
        CampaignCustomerMatchingOperation? receipt = null;
        db.Attach(session);
        try
        {
            session.ApplyDelta(expectedRevision, delta.Added, delta.Removed, clock.UtcNow);
            receipt = CampaignCustomerMatchingOperation.CreateDelta(session, operationId, fingerprint, expectedRevision,
                kind, requestedAdd, delta.Added, delta.Removed);
            db.Add(receipt);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return new CampaignCustomerDeltaReceipt(Snapshot(session), delta.Added, delta.Removed);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally
        {
            db.Entry(session).State = EntityState.Detached;
            if (receipt is not null) db.Entry(receipt).State = EntityState.Detached;
        }
    }

    private async Task<int> StageRemovalBatchAsync(CampaignCustomerEditSession session, Guid[] ids, CancellationToken token)
    {
        // New selections disappear from the overlay; committed base selections get a FALSE override.
        var removedAdditions = await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM promotion.campaign_customer_edit_members
            WHERE session_id = {session.SessionId} AND is_selected = TRUE AND customer_user_id = ANY({ids})
            """, token);
        var removedBase = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO promotion.campaign_customer_edit_members(session_id, customer_user_id, is_selected)
            SELECT {session.SessionId}, m.customer_user_id, FALSE
            FROM promotion.campaign_customer_selection_members m
            WHERE m.selection_set_id = {session.SelectionSetId} AND m.customer_user_id = ANY({ids})
            ON CONFLICT (session_id, customer_user_id) DO NOTHING
            """, token);
        return removedAdditions + removedBase;
    }

    private async Task RequireAdmittedAsync(CampaignCustomerDirectoryGrant grant, Guid[] ids, CancellationToken token)
    {
        if (ids.Length == 0) return;
        var allowed = await customers.ReadAdmittedUserIdsAsync(ids, new AdminCustomerSelectionScope(grant.SellerPartyId, grant.Market), token);
        if (allowed.Count != ids.Length || !ids.ToHashSet().SetEquals(allowed))
            throw new ContractOperationException(PromotionErrorCodes.Missing);
    }
}
