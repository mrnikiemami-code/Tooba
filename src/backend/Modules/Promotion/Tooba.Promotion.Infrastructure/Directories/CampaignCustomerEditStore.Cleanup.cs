using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignCustomerEditStore
{
    /// <summary>
    /// Internal maintenance only. Bounded by session count; acquires campaign locks in the same order
    /// as normal mutations and skips campaigns currently being edited. Retains session and operation receipts.
    /// </summary>
    public async Task<int> CleanupExpiredAsync(int batchSize, CancellationToken token)
    {
        if (batchSize is < 1 or > 20) Invalid();
        await guard.EnsureCanMutateAsync(token);
        EnsureClean();
        var now = clock.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var campaignIds = await db.Database.SqlQuery<Guid>($"""
            SELECT c.campaign_id AS "Value"
            FROM promotion.commercial_campaigns c
            WHERE EXISTS (
                SELECT 1 FROM promotion.campaign_customer_edit_sessions s
                WHERE s.campaign_id = c.campaign_id AND s.state = 'editing'
                  AND s.expires_at <= {now})
            ORDER BY c.campaign_id
            LIMIT {batchSize}
            FOR UPDATE OF c SKIP LOCKED
            """).ToArrayAsync(token);
        var count = await CleanupExpiredInLockedCampaignsAsync(campaignIds, now, batchSize, token);
        await tx.CommitAsync(token);
        return count;
    }

    private async Task<int> CleanupExpiredInLockedCampaignsAsync(Guid[] campaignIds, DateTimeOffset now,
        int batchSize, CancellationToken token)
    {
        if (campaignIds.Length == 0) return 0;
        var expired = await db.Set<CampaignCustomerEditSession>().AsNoTracking()
            .Where(x => campaignIds.Contains(x.CampaignId) && x.State == "editing" && x.ExpiresAt <= now)
            .OrderBy(x => x.ExpiresAt).ThenBy(x => x.SessionId).Take(batchSize)
            .Select(x => x.SessionId).ToArrayAsync(token);
        if (expired.Length == 0) return 0;

        // State first; if any concurrent/stale row or overflow is detected, the enclosing transaction rolls back.
        // The campaign lock serializes this with begin, delta, all-matching, confirm and cancel.
        var changed = await db.Set<CampaignCustomerEditSession>()
            .Where(x => expired.Contains(x.SessionId) && x.State == "editing" && x.ExpiresAt <= now
                && x.Revision < long.MaxValue)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.State, "expired")
                .SetProperty(x => x.ClosedAt, now)
                .SetProperty(x => x.Revision, x => x.Revision + 1), token);
        if (changed != expired.Length) Conflict();
        await db.Set<CampaignCustomerEditMember>().Where(x => expired.Contains(x.SessionId)).ExecuteDeleteAsync(token);
        return changed;
    }
}
