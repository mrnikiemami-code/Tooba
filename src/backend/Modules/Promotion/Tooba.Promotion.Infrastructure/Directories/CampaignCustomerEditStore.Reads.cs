using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.Order.Contracts.Admin;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignCustomerEditStore
{
/// <summary>Promotion public member.</summary>
    public async Task<CampaignCustomerDirectoryPage> ReadCandidatesAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, Guid sessionId, long expectedRevision, GridQueryRequest query, CancellationToken token)
    {
        CampaignCustomerPagePolicy.Validate(query);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var session = await LoadSelectionReadAsync(scope, grant, sessionId, expectedRevision, token);
        GridPageResponse<AdminCustomerSelectionCandidate> page;
        try { page = await customers.ReadCandidatePageAsync(query, Population(grant), token); }
        catch (GridQueryValidationException) { throw new ContractOperationException(PromotionErrorCodes.CampaignValidation); }
        if (page.Items.Count > query.PageSize || page.Page != query.Page || page.PageSize != query.PageSize) Conflict();
        var keys = page.Items.Select(x => x.CustomerUserId).ToArray();
        var selected = (await ProbeEffectiveAsync(session, keys, token)).ToHashSet();
        if (!session.IsActiveAt(clock.UtcNow)) Conflict();
        await tx.CommitAsync(token);
        return new(page.Items.Select(x => DirectoryRow(x, selected.Contains(x.CustomerUserId))).ToArray(),
            page.Page, page.PageSize, page.TotalCount, session.Revision);
    }

/// <summary>Promotion public member.</summary>
    public async Task<CampaignCustomerProbeReceipt> ProbeAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, Guid sessionId, long expectedRevision, IReadOnlyCollection<Guid> ids, CancellationToken token)
    {
        var keys = CampaignCustomerPagePolicy.ValidateProbe(ids);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var session = await LoadSelectionReadAsync(scope, grant, sessionId, expectedRevision, token);
        await RequireAdmittedAsync(grant, keys, token);
        var selected = await ProbeEffectiveAsync(session, keys, token);
        if (!session.IsActiveAt(clock.UtcNow)) Conflict();
        await tx.CommitAsync(token);
        return new(selected, session.Revision);
    }

/// <summary>Promotion public member.</summary>
    public async Task<CampaignCustomerDirectoryPage> ReadSelectedAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, Guid sessionId, long expectedRevision, GridQueryRequest query, CancellationToken token)
    {
        CampaignCustomerPagePolicy.Validate(query);
        // Selected pages use stable UserId order. Reject requested arbitrary sorts until the bounded ordered
        // cross-module contract supports them; do not silently return a differently sorted page.
        if (query.Sort is { Count: > 0 }) Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var session = await LoadSelectionReadAsync(scope, grant, sessionId, expectedRevision, token);
        var population = Population(grant);
        AdminCustomerMatchingQuery normalized;
        try { normalized = customers.PrepareMatchingQuery(query, population); }
        catch (GridQueryValidationException) { throw new ContractOperationException(PromotionErrorCodes.CampaignValidation); }

        var window = new CampaignCustomerSelectedPageWindow(query.Page, query.PageSize);
        if (session.MemberCount > 0)
        {
            // Small selections are always selected-first. For large sets, a count is only a strategy
            // hint: the actual filtered count is derived from the chosen snapshot intersection.
            var hint = session.MemberCount >= CampaignCustomerSelectionIntersection.MergeThreshold
                ? await customers.CountMatchingAsync(normalized.Query, token, population) : int.MaxValue;
            var matches = CampaignCustomerSelectionIntersection.UseMerge(session.MemberCount, hint)
                ? CampaignCustomerSelectionIntersection.MergeAsync(StreamEffectiveIdsAsync(session, token),
                    customers.ReadMatchingCustomerUserIdsAsync(normalized.Query, token, population), token)
                : customers.ReadMatchingSelectedUserIdsAsync(normalized.Query, population,
                    StreamEffectiveBatchesAsync(session, token), token);
            await foreach (var id in matches.WithCancellation(token))
                window.Accept(id);
        }
        if (window.TotalCount > session.MemberCount) Conflict();
        IReadOnlyList<AdminCustomerSelectionCandidate> hydrated = window.Ids.Count == 0
            ? [] : await customers.ReadByUserIdsAsync(window.Ids, token, population);
        var byId = hydrated.ToDictionary(x => x.CustomerUserId);
        if (byId.Count != window.Ids.Count || window.Ids.Any(x => !byId.ContainsKey(x))) Conflict();
        if (!session.IsActiveAt(clock.UtcNow)) Conflict();
        await tx.CommitAsync(token);
        return new(window.Ids.Select(x => DirectoryRow(byId[x], true)).ToArray(),
            query.Page, query.PageSize, window.TotalCount, session.Revision);
    }

    private async Task<CampaignCustomerEditSession> LoadSelectionReadAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, Guid sessionId, long expectedRevision, CancellationToken token)
    {
        Validate(scope, sessionId);
        CampaignCustomerDirectoryGrantPolicy.Require(scope, grant);
        if (expectedRevision < 1) Invalid();
        var campaign = await RequireCampaignAsync(scope, false, token);
        RequireCampaignScope(scope, grant, campaign);
        var session = await RequireBoundSessionAsync(scope, grant, sessionId, token);
        if (!session.IsActiveAt(clock.UtcNow) || session.Revision != expectedRevision) Conflict();
        var set = await ReadSetAsync(campaign.CampaignId, session.Side, session.CriterionId, token);
        session.RequireBase(campaign, set);
        // The revision-bound, authorized temporary session can stage a not-yet-saved criterion.
        await RequireDirectCriterionAsync(campaign.CampaignId, session.Side, session.CriterionId, token,
            campaign.Status == CampaignStatuses.Draft && set is null && session.BaseSetRevision == 0);
        return session;
    }

    private async Task<Guid[]> ProbeEffectiveAsync(CampaignCustomerEditSession session, Guid[] keys, CancellationToken token)
    {
        if (keys.Length == 0) return [];
        if (keys.Length > CampaignCustomerDeltaPolicy.MaximumIds) Invalid();
        var baseIds = await db.Set<CampaignCustomerSelectionMember>().AsNoTracking()
            .Where(x => x.SelectionSetId == session.SelectionSetId && keys.Contains(x.CustomerUserId))
            .Select(x => x.CustomerUserId).ToArrayAsync(token);
        var overrides = await db.Set<CampaignCustomerEditMember>().AsNoTracking()
            .Where(x => x.SessionId == session.SessionId && keys.Contains(x.CustomerUserId))
            .ToDictionaryAsync(x => x.CustomerUserId, x => x.IsSelected, token);
        var baseSet = baseIds.ToHashSet();
        return keys.Where(id => overrides.TryGetValue(id, out var selected) ? selected : baseSet.Contains(id)).ToArray();
    }

    private static AdminCustomerSelectionScope Population(CampaignCustomerDirectoryGrant grant) =>
        new(grant.SellerPartyId, grant.Market);

    private static CampaignCustomerDirectoryRow DirectoryRow(AdminCustomerSelectionCandidate row, bool selected) =>
        new(row.CustomerUserId, row.DisplayName, row.ContactMobile, row.OrderCount, row.LastOrderAt, row.Status, selected);
}
