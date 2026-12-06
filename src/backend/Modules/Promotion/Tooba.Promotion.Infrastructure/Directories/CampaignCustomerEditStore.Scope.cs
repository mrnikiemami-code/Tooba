using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignCustomerEditStore
{
    // A restricted confirmation must authorize removals too, including base rows absent from the effective set.
    private async Task RequireRemovedMembersAdmittedAsync(CampaignCustomerEditSession session,
        CampaignCustomerDirectoryGrant grant, CancellationToken token)
    {
        Guid? after = null;
        while (true)
        {
            var ids = await db.Database.SqlQuery<Guid>($"""
                SELECT customer_user_id AS "Value"
                FROM promotion.campaign_customer_edit_members
                WHERE session_id = {session.SessionId} AND is_selected = FALSE
                  AND (CAST({after} AS uuid) IS NULL OR customer_user_id > {after})
                ORDER BY customer_user_id LIMIT {CampaignCustomerDeltaPolicy.MaximumIds}
                """).ToArrayAsync(token);
            if (ids.Length == 0) return;
            await RequireAdmittedAsync(grant, ids, token);
            if (ids.Length < CampaignCustomerDeltaPolicy.MaximumIds) return;
            after = ids[^1];
        }
    }
}
