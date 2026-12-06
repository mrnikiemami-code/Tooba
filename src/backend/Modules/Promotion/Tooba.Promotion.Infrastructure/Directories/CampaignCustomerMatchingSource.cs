using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.Order.Contracts.Admin;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Cross-module read through Order Contracts only; Order owns the scoped normalized query and source transaction.</summary>
internal sealed class CampaignCustomerMatchingSource(IAdminCustomerSelectionSource source, IPromotionCampaignDraftStore campaigns)
    : ICampaignCustomerMatchingSource
{
/// <summary>Promotion public member.</summary>
    public CampaignCustomerMatchingPlan PrepareMatches(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, GridQueryRequest request, CancellationToken token)
    {
        CampaignCustomerDirectoryGrantPolicy.Require(scope, grant);
        var population = new AdminCustomerSelectionScope(grant.SellerPartyId, grant.Market);
        var prepared = Prepare(request, population);
        return new CampaignCustomerMatchingPlan(prepared.Fingerprint, grant,
            source.ReadMatchingCustomerUserIdsAsync(prepared.Query, token, population));
    }

/// <summary>Promotion public member.</summary>
    public async Task<CampaignCustomerMatchingPreview> PreviewMatchesAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, GridQueryRequest request, CancellationToken token)
    {
        CampaignCustomerDirectoryGrantPolicy.Require(scope, grant);
        var campaign = await campaigns.GetAsync(scope.Campaign, token);
        CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(scope, grant, campaign.SellerPartyId);
        var population = new AdminCustomerSelectionScope(grant.SellerPartyId, grant.Market);
        var prepared = Prepare(request, population);
        return new CampaignCustomerMatchingPreview(prepared.Fingerprint,
            await source.CountMatchingAsync(prepared.Query, token, population));
    }

    private AdminCustomerMatchingQuery Prepare(GridQueryRequest request, AdminCustomerSelectionScope population)
    {
        if (request is null) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        try { return source.PrepareMatchingQuery(request, population); }
        catch (GridQueryValidationException) { throw new ContractOperationException(PromotionErrorCodes.CampaignValidation); }
    }
}
