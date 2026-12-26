using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignCustomerEditStore
{
    /// <summary>Atomically stages all matching customers as a sparse union, using bounded Order-owned reads.</summary>
    public async Task<CampaignCustomerAllMatchingReceipt> SelectAllMatchingAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, Guid sessionId, Guid operationId, long expectedRevision,
        int expectedMatchingCount, string confirmedFingerprint, CampaignCustomerMatchingPlan plan, CancellationToken token)
    {
        Validate(scope, sessionId);
        CampaignCustomerDirectoryGrantPolicy.Require(scope, grant);
        if (operationId == Guid.Empty || expectedRevision < 1 || expectedMatchingCount < 0
            || expectedMatchingCount > CampaignCustomerSelectionSet.MaximumMembers || plan?.Matches is null
            || !CampaignCustomerMatchingOperation.IsFingerprint(confirmedFingerprint)) Invalid();
        if (plan!.Grant != grant || !string.Equals(confirmedFingerprint, plan.Fingerprint, StringComparison.Ordinal)) Conflict();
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
            prior.RequireReplay(confirmedFingerprint, expectedRevision, expectedMatchingCount);
            await tx.CommitAsync(token);
            return MatchingReceipt(session, prior);
        }
        if (!session.IsActiveAt(clock.UtcNow) || session.Revision != expectedRevision) Conflict();
        var set = await ReadSetAsync(campaign.CampaignId, session.Side, session.CriterionId, token);
        session.RequireBase(campaign, set);
        // The revision-bound, authorized temporary session can stage a not-yet-saved criterion.
        await RequireDirectCriterionAsync(campaign.CampaignId, session.Side, session.CriterionId, token,
            campaign.Status == CampaignStatuses.Draft && set is null && session.BaseSetRevision == 0);

        var added = await CampaignCustomerMatchingBatch.StageAsync(plan!.Matches, expectedMatchingCount,
            session.MemberCount, (ids, ct) => StageMatchingBatchAsync(session, ids, ct), token);
        CampaignCustomerMatchingOperation? receipt = null;
        db.Attach(session);
        try
        {
            // Advance exactly once, even for an empty/no-op union; recheck expiry after the full source stream.
            session.ApplyDelta(expectedRevision, added, 0, clock.UtcNow);
            receipt = CampaignCustomerMatchingOperation.Create(session, operationId, confirmedFingerprint, expectedRevision,
                expectedMatchingCount, added);
            db.Add(receipt);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return MatchingReceipt(session, receipt);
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

    // Historical successful result, not the current session state. GetAsync independently refreshes current state.
    private static CampaignCustomerAllMatchingReceipt MatchingReceipt(CampaignCustomerEditSession session,
        CampaignCustomerMatchingOperation receipt) =>
        new(new CampaignCustomerEditSnapshot(session.SessionId, session.SelectionSetId, session.CriterionId, session.Side,
            session.BaseCampaignRevision, session.BaseSetRevision, receipt.ResultRevision, receipt.MemberCount,
            "editing", session.ExpiresAt, null, null), receipt.OperationId, receipt.MatchingCount, receipt.AddedCount);

    private async Task<int> StageMatchingBatchAsync(CampaignCustomerEditSession session, Guid[] ids, CancellationToken token)
    {
        // Restoring a removed base member deletes its FALSE override; absence then inherits the base.
        var restored = await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM promotion.campaign_customer_edit_members d
            USING promotion.campaign_customer_selection_members m
            WHERE d.session_id = {session.SessionId} AND d.is_selected = FALSE
              AND d.customer_user_id = ANY({ids}) AND m.selection_set_id = {session.SelectionSetId}
              AND m.customer_user_id = d.customer_user_id
            """, token);

        // Non-base members receive a TRUE override; already selected members are not counted twice.
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO promotion.campaign_customer_edit_members(session_id, customer_user_id, is_selected)
            SELECT {session.SessionId}, candidate.customer_user_id, TRUE
            FROM unnest(CAST({ids} AS uuid[])) AS candidate(customer_user_id)
            WHERE NOT EXISTS (
                SELECT 1 FROM promotion.campaign_customer_selection_members m
                WHERE m.selection_set_id = {session.SelectionSetId}
                  AND m.customer_user_id = candidate.customer_user_id)
            ON CONFLICT (session_id, customer_user_id) DO NOTHING
            """, token);
        return restored + inserted;
    }
}
