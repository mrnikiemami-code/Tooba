using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;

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
        await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.ReadCommitted, token);
        var campaign = await RequireCampaignAsync(scope, true, token);
        RequireCampaignScope(scope, grant, campaign);
        if (campaign.Revision != expectedCampaignRevision) Conflict();
        // Typed membership criteria must still be owned, active and in scope in the owning module,
        // validated under the campaign lock before any topology is persisted.
        await RequireTypedCriteriaAdmissibleAsync(campaign, grant, normalized, token);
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
        // RequireCampaignAsync is no-tracking. BindMarket ran before Attach, so EF would
        // otherwise take the new value as its original snapshot and never persist it.
        if (normalized.Nodes.Any(n => n.Kind is "membership_level" or "customer_group"))
            db.Entry(campaign).Property(x => x.Market).IsModified = true;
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
        await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.RepeatableRead, token);
        var campaign = await RequireCampaignAsync(scope, false, token);
        RequireCampaignScope(scope, grant, campaign);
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
        await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.RepeatableRead, token);
        var campaign = await RequireCampaignAsync(scope, false, token);
        RequireCampaignScope(scope, grant, campaign);
        await RequireCriterionAsync(campaign.CampaignId, "direct_customer", side, criterionId, token);
        var set = await ReadSetAsync(campaign.CampaignId, side, criterionId, token);
        if (set is not null && IsRestricted(grant))
            await RequireCommittedSetAdmittedAsync(set, grant, token);
        await tx.CommitAsync(token);
        return new(side, criterionId, set?.SelectionSetId, set?.MemberCount ?? 0, set?.Revision ?? 0, campaign.Revision);
    }

    private Task RequireCommittedSetAdmittedAsync(CampaignCustomerSelectionSet set,
        CampaignCustomerDirectoryGrant grant, CancellationToken token)
    {
        // The committed reference is a public read; use the same exact adaptive admission as edit
        // confirmation, without repeating a keyset SQL query for every 200 stored members.
        var ids = db.Set<CampaignCustomerSelectionMember>().AsNoTracking()
            .Where(x => x.SelectionSetId == set.SelectionSetId)
            .OrderBy(x => x.CustomerUserId).Select(x => x.CustomerUserId).AsAsyncEnumerable();
        return RequireAdmissionStreamAsync(ids, set.MemberCount, grant, token);
    }

    // Selection sessions remain direct-customer only; typed membership criteria never accept session members.
    private async Task RequireTypedCriteriaAdmissibleAsync(CommercialCampaign campaign, CampaignCustomerDirectoryGrant grant,
        CampaignCustomerTreeDefinition normalized, CancellationToken token)
    {
        if (!normalized.Nodes.Any(n => n.Kind is "membership_level" or "customer_group")) return;
        var market = grant.Market ?? storeMarket.Current?.Market;
        // A seller-owned campaign with no effective market cannot prove its audience scope; fail closed.
        if (string.IsNullOrWhiteSpace(market)) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        var currentEdition = edition.Current?.Edition
            ?? throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        var tenantId = commerce.Current?.Tenant?.TenantId.Value.Trim();
        // The campaign keeps the market its typed targeting was authored under; a conflicting later save fails.
        if (!campaign.BindMarket(market))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        await membership.RequireAdmissibleTreeAsync(normalized.Nodes, market, campaign.SellerPartyId, currentEdition, tenantId, token);
    }

    private async Task RequireDirectCriterionAsync(Guid campaignId, string side, Guid criterionId, CancellationToken token,
        bool allowDraftCriterion = false)
    {
        var tree = await db.Set<CampaignCustomerTargetTree>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId, token);
        if (tree is null)
        {
            if (allowDraftCriterion) return;
            throw new ContractOperationException(PromotionErrorCodes.Missing);
        }
        if (allowDraftCriterion) tree.RequireEditableDirectCriterion(side, criterionId);
        else tree.RequireDirectCriterion(side, criterionId);
    }

    private async Task RequireCriterionAsync(Guid campaignId, string kind, string side, Guid criterionId, CancellationToken token)
    {
        var tree = await db.Set<CampaignCustomerTargetTree>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
        if (kind == "direct_customer") tree.RequireDirectCriterion(side, criterionId);
        else tree.RequireMembershipCriterion(kind, side, criterionId);
    }
}
