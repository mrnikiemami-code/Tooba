using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignCustomerEditStore
{
    // All consumers share the same sparse effective set. Callers own the consistent read/write transaction.
    private IQueryable<Guid> EffectiveIdsQuery(CampaignCustomerEditSession session) =>
        db.Database.SqlQuery<Guid>($"""
            SELECT effective.customer_user_id AS "Value"
            FROM (
                SELECT m.customer_user_id
                FROM promotion.campaign_customer_selection_members m
                WHERE m.selection_set_id = {session.SelectionSetId}
                  AND NOT EXISTS (
                      SELECT 1 FROM promotion.campaign_customer_edit_members d
                      WHERE d.session_id = {session.SessionId} AND d.customer_user_id = m.customer_user_id
                        AND d.is_selected = FALSE)
                UNION ALL
                SELECT d.customer_user_id
                FROM promotion.campaign_customer_edit_members d
                WHERE d.session_id = {session.SessionId} AND d.is_selected = TRUE
                  AND NOT EXISTS (
                      SELECT 1 FROM promotion.campaign_customer_selection_members m
                      WHERE m.selection_set_id = {session.SelectionSetId} AND m.customer_user_id = d.customer_user_id)
            ) effective
            ORDER BY effective.customer_user_id
            """);

    // Single ordered reader for large intersections. No paging round trip or full ID array.
    private async IAsyncEnumerable<Guid> StreamEffectiveIdsAsync(CampaignCustomerEditSession session,
        [EnumeratorCancellation] CancellationToken token)
    {
        var seen = 0;
        await foreach (var id in EffectiveIdsQuery(session).AsAsyncEnumerable().WithCancellation(token))
        {
            if (++seen > session.MemberCount) Conflict();
            yield return id;
        }
        if (seen != session.MemberCount) Conflict();
    }

    private IAsyncEnumerable<Guid[]> StreamEffectiveBatchesAsync(CampaignCustomerEditSession session, CancellationToken token) =>
        StreamAdmissionBatchesAsync(StreamEffectiveIdsAsync(session, token), token);

    // Keep the Promotion reader open once, while Order uses its own DbContext.
    private static async IAsyncEnumerable<Guid[]> StreamAdmissionBatchesAsync(IAsyncEnumerable<Guid> source,
        [EnumeratorCancellation] CancellationToken token)
    {
        var batch = new List<Guid>(CampaignCustomerDeltaPolicy.MaximumIds);
        await foreach (var id in source.WithCancellation(token))
        {
            batch.Add(id);
            if (batch.Count != CampaignCustomerDeltaPolicy.MaximumIds) continue;
            yield return batch.ToArray();
            batch.Clear();
        }
        if (batch.Count != 0) yield return batch.ToArray();
    }

    private Task RequireWholeEffectiveSelectionAdmittedAsync(CampaignCustomerEditSession session,
        CampaignCustomerDirectoryGrant grant, CancellationToken token) =>
        RequireAdmissionStreamAsync(StreamEffectiveIdsAsync(session, token), session.MemberCount, grant, token);

    // An empty matching query represents the same scoped checkout population as explicit admission.
    // The count is only a strategy hint; admission always checks the actual identities.
    private async Task RequireAdmissionStreamAsync(IAsyncEnumerable<Guid> required, int expectedCount,
        CampaignCustomerDirectoryGrant grant, CancellationToken token)
    {
        if (expectedCount >= CampaignCustomerSelectionIntersection.MergeThreshold)
        {
            var query = new GridQueryRequest(1, 20, null, [], []);
            var population = Population(grant);
            var hint = await customers.CountMatchingAsync(query, token, population);
            if (CampaignCustomerSelectionIntersection.UseMerge(expectedCount, hint))
            {
                var admitted = 0;
                await foreach (var id in CampaignCustomerSelectionIntersection.MergeAsync(required,
                    customers.ReadMatchingCustomerUserIdsAsync(query, token, population), token))
                    admitted++;
                if (admitted != expectedCount)
                    throw new ContractOperationException(PromotionErrorCodes.Missing);
                return;
            }
        }

        var seen = 0;
        await foreach (var ids in StreamAdmissionBatchesAsync(required, token).WithCancellation(token))
        {
            seen += ids.Length;
            if (seen > expectedCount) Conflict();
            await RequireAdmittedAsync(grant, ids, token);
        }
        if (seen != expectedCount) Conflict();
    }
}
