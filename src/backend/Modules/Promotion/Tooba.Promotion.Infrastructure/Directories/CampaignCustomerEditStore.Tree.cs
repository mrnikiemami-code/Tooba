using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignCustomerEditStore
{
/// <summary>Promotion public member.</summary>
    public async Task<CampaignCustomerTreeReceipt> SaveTreeAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, long expectedCampaignRevision,
        CampaignCustomerTreeDefinition definition, CancellationToken token)
    {
        CampaignCustomerDirectoryGrantPolicy.Require(scope, grant);
        if (expectedCampaignRevision < 1) Invalid();
        var normalized = CampaignCustomerTargetTree.Validate(definition);
        await guard.EnsureCanMutateAsync(token);
        EnsureClean();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var campaign = await RequireCampaignAsync(scope, true, token);
        CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(scope, grant, campaign.SellerPartyId);
        if (campaign.Revision != expectedCampaignRevision) Conflict();
        // A tree replacement cannot orphan a populated set. An empty criterion may be removed
        // only when the owning store independently proves there are no actual member rows.
        var include = normalized.Nodes.Where(n => n.Kind == "direct_customer" && n.Side == "include").Select(n => n.Id).ToArray();
        var exclude = normalized.Nodes.Where(n => n.Kind == "direct_customer" && n.Side == "exclude").Select(n => n.Id).ToArray();
        var orphaned = db.Set<CampaignCustomerSelectionSet>().Where(x => x.CampaignId == campaign.CampaignId
            && ((x.Side == "include" && !include.Contains(x.CriterionId)) || (x.Side == "exclude" && !exclude.Contains(x.CriterionId))));
        if (await orphaned.AnyAsync(x => x.MemberCount != 0
            || db.Set<CampaignCustomerSelectionMember>().Any(m => m.SelectionSetId == x.SelectionSetId), token))
            Conflict();
        // The campaign lock and revision protect active sessions: any session over a removed empty
        // set will conflict at the next edit/confirm. Historical terminal receipts remain untouched.
        await orphaned.ExecuteDeleteAsync(token);
        var existing = await db.Set<CampaignCustomerTargetTree>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaign.CampaignId, token);
        var tree = existing ?? CampaignCustomerTargetTree.Create(campaign.CampaignId, normalized);
        db.Attach(campaign);
        if (existing is null) db.Add(tree); else db.Attach(tree);
        try
        {
            if (existing is not null) tree.Replace(normalized);
            campaign.AdvanceRevision(expectedCampaignRevision, clock.UtcNow);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return new(tree.Read(), campaign.Revision);
        }
        catch (DbUpdateConcurrencyException) { throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict); }
        finally
        {
            db.Entry(tree).State = EntityState.Detached;
            db.Entry(campaign).State = EntityState.Detached;
        }
    }

/// <summary>Promotion public member.</summary>
    public async Task<CampaignCustomerTreeReceipt> ReadTreeAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, CancellationToken token)
    {
        CampaignCustomerDirectoryGrantPolicy.Require(scope, grant);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var campaign = await RequireCampaignAsync(scope, false, token);
        CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(scope, grant, campaign.SellerPartyId);
        var tree = await db.Set<CampaignCustomerTargetTree>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaign.CampaignId, token);
        await tx.CommitAsync(token);
        return new(tree?.Read(), campaign.Revision);
    }

/// <summary>Promotion public member.</summary>
    public async Task<CampaignCustomerCommittedSelection> InspectCommittedSelectionAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, string side, Guid criterionId, CancellationToken token)
    {
        CampaignCustomerDirectoryGrantPolicy.Require(scope, grant);
        if (criterionId == Guid.Empty || side is not ("include" or "exclude")) Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var campaign = await RequireCampaignAsync(scope, false, token);
        CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(scope, grant, campaign.SellerPartyId);
        await RequireDirectCriterionAsync(campaign.CampaignId, side, criterionId, token);
        var set = await ReadSetAsync(campaign.CampaignId, side, criterionId, token);
        if (set is not null && IsRestricted(grant))
            await RequireCommittedSetAdmittedAsync(set, grant, token);
        await tx.CommitAsync(token);
        return new(side, criterionId, set?.SelectionSetId, set?.MemberCount ?? 0, set?.Revision ?? 0, campaign.Revision);
    }

    private async Task RequireCommittedSetAdmittedAsync(CampaignCustomerSelectionSet set,
        CampaignCustomerDirectoryGrant grant, CancellationToken token)
    {
        Guid? after = null;
        var seen = 0;
        while (true)
        {
            var ids = await db.Database.SqlQuery<Guid>($"""
                SELECT customer_user_id AS "Value"
                FROM promotion.campaign_customer_selection_members
                WHERE selection_set_id = {set.SelectionSetId}
                  AND (CAST({after} AS uuid) IS NULL OR customer_user_id > {after})
                ORDER BY customer_user_id LIMIT {CampaignCustomerDeltaPolicy.MaximumIds}
                """).ToArrayAsync(token);
            if (ids.Length == 0) break;
            await RequireAdmittedAsync(grant, ids, token);
            seen += ids.Length;
            if (seen > set.MemberCount) Conflict();
            if (ids.Length < CampaignCustomerDeltaPolicy.MaximumIds) break;
            after = ids[^1];
        }
        if (seen != set.MemberCount) Conflict();
    }

    private async Task RequireDirectCriterionAsync(Guid campaignId, string side, Guid criterionId, CancellationToken token)
    {
        var tree = await db.Set<CampaignCustomerTargetTree>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
        tree.RequireDirectCriterion(side, criterionId);
    }
}
