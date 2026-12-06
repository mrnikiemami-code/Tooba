using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignCustomerEditStore
{
    // All consumers share the same sparse effective set. Callers own the consistent read/write transaction.
    private IQueryable<Guid> EffectiveIdsQuery(CampaignCustomerEditSession session, Guid? after, int? limit) =>
        db.Database.SqlQuery<Guid>($"""
            SELECT effective.customer_user_id AS "Value"
            FROM (
                SELECT m.customer_user_id
                FROM promotion.campaign_customer_selection_members m
                WHERE m.selection_set_id = {session.SelectionSetId}
                  AND (CAST({after} AS uuid) IS NULL OR m.customer_user_id > {after})
                  AND NOT EXISTS (
                      SELECT 1 FROM promotion.campaign_customer_edit_members d
                      WHERE d.session_id = {session.SessionId} AND d.customer_user_id = m.customer_user_id
                        AND d.is_selected = FALSE)
                UNION ALL
                SELECT d.customer_user_id
                FROM promotion.campaign_customer_edit_members d
                WHERE d.session_id = {session.SessionId} AND d.is_selected = TRUE
                  AND (CAST({after} AS uuid) IS NULL OR d.customer_user_id > {after})
                  AND NOT EXISTS (
                      SELECT 1 FROM promotion.campaign_customer_selection_members m
                      WHERE m.selection_set_id = {session.SelectionSetId} AND m.customer_user_id = d.customer_user_id)
            ) effective
            ORDER BY effective.customer_user_id
            LIMIT CAST({limit} AS integer)
            """);

    private Task<Guid[]> ReadEffectiveIdsAsync(CampaignCustomerEditSession session, Guid? after, int limit, CancellationToken token) =>
        EffectiveIdsQuery(session, after, limit).ToArrayAsync(token);

    // Single ordered reader for large intersections. No paging round trip or full ID array.
    private async IAsyncEnumerable<Guid> StreamEffectiveIdsAsync(CampaignCustomerEditSession session,
        [EnumeratorCancellation] CancellationToken token)
    {
        var seen = 0;
        await foreach (var id in EffectiveIdsQuery(session, null, null).AsAsyncEnumerable().WithCancellation(token))
        {
            if (++seen > session.MemberCount) Conflict();
            yield return id;
        }
        if (seen != session.MemberCount) Conflict();
    }

    private async IAsyncEnumerable<Guid[]> StreamEffectiveBatchesAsync(CampaignCustomerEditSession session,
        [EnumeratorCancellation] CancellationToken token)
    {
        Guid? after = null;
        var seen = 0;
        while (true)
        {
            var ids = await ReadEffectiveIdsAsync(session, after, CampaignCustomerDeltaPolicy.MaximumIds, token);
            if (ids.Length == 0) break;
            seen += ids.Length;
            if (seen > session.MemberCount) Conflict();
            yield return ids;
            if (ids.Length < CampaignCustomerDeltaPolicy.MaximumIds) break;
            after = ids[^1];
        }
        if (seen != session.MemberCount) Conflict();
    }

    private async Task RequireWholeEffectiveSelectionAdmittedAsync(CampaignCustomerEditSession session,
        CampaignCustomerDirectoryGrant grant, CancellationToken token)
    {
        await foreach (var ids in StreamEffectiveBatchesAsync(session, token).WithCancellation(token))
            await RequireAdmittedAsync(grant, ids, token);
    }
}
