using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignCustomerEditStore
{
    private const int CleanupOverlayLimit = 200;

    /// <summary>Internal maintenance; bounded session transitions and bounded overlay deletion.</summary>
    public async Task<CampaignCustomerCleanupReceipt> CleanupExpiredAsync(int batchSize, CancellationToken token)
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
                WHERE s.campaign_id = c.campaign_id AND (
                    (s.state = 'editing' AND s.expires_at <= {now})
                    OR (s.state = 'expired' AND EXISTS (
                        SELECT 1 FROM promotion.campaign_customer_edit_members d WHERE d.session_id = s.session_id))))
            ORDER BY c.campaign_id
            LIMIT {batchSize}
            FOR UPDATE OF c SKIP LOCKED
            """).ToArrayAsync(token);
        var receipt = await CleanupExpiredInLockedCampaignsAsync(campaignIds, now, batchSize, token);
        await tx.CommitAsync(token);
        return receipt;
    }

    private async Task<CampaignCustomerCleanupReceipt> CleanupExpiredInLockedCampaignsAsync(Guid[] campaignIds,
        DateTimeOffset now, int batchSize, CancellationToken token)
    {
        if (campaignIds.Length == 0) return new(0, 0);
        var expired = await db.Set<CampaignCustomerEditSession>().AsNoTracking()
            .Where(x => campaignIds.Contains(x.CampaignId) && x.State == "editing" && x.ExpiresAt <= now)
            .OrderBy(x => x.ExpiresAt).ThenBy(x => x.SessionId).Take(batchSize)
            .Select(x => x.SessionId).ToArrayAsync(token);
        var changed = 0;
        if (expired.Length > 0)
        {
            changed = await db.Set<CampaignCustomerEditSession>()
                .Where(x => expired.Contains(x.SessionId) && x.State == "editing" && x.ExpiresAt <= now
                    && x.Revision < long.MaxValue)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.State, "expired")
                    .SetProperty(x => x.ClosedAt, now)
                    .SetProperty(x => x.Revision, x => x.Revision + 1), token);
            if (changed != expired.Length) Conflict();
        }

        // Terminal sessions cannot be edited, so residue can safely be removed in small later calls.
        // Retain both the closed session and all operation receipts; never touch committed members.
        var deleted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH batch AS (
                SELECT d.session_id, d.customer_user_id
                FROM promotion.campaign_customer_edit_members d
                JOIN promotion.campaign_customer_edit_sessions s ON s.session_id = d.session_id
                WHERE s.campaign_id = ANY({campaignIds}) AND s.state = 'expired'
                ORDER BY d.session_id, d.customer_user_id
                LIMIT {CleanupOverlayLimit}
            )
            DELETE FROM promotion.campaign_customer_edit_members d
            USING batch b WHERE d.session_id = b.session_id AND d.customer_user_id = b.customer_user_id
            """, token);
        if (deleted < 0 || deleted > CleanupOverlayLimit) Conflict();
        return new(changed, deleted);
    }
}
