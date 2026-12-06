using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignCustomerEditStore
{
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
        // A tree replacement must not orphan or change the side of any existing set.
        // Legacy sets can only be recovered by explicit authoring of their exact stable criterion.
        var include = normalized.Nodes.Where(n => n.Kind == "direct_customer" && n.Side == "include").Select(n => n.Id).ToArray();
        var exclude = normalized.Nodes.Where(n => n.Kind == "direct_customer" && n.Side == "exclude").Select(n => n.Id).ToArray();
        if (await db.Set<CampaignCustomerSelectionSet>().AsNoTracking().AnyAsync(x => x.CampaignId == campaign.CampaignId
            && ((x.Side == "include" && !include.Contains(x.CriterionId)) || (x.Side == "exclude" && !exclude.Contains(x.CriterionId))), token))
            Conflict();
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

    private async Task RequireDirectCriterionAsync(Guid campaignId, string side, Guid criterionId, CancellationToken token)
    {
        var tree = await db.Set<CampaignCustomerTargetTree>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
        tree.RequireDirectCriterion(side, criterionId);
    }
}
