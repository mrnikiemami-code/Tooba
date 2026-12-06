using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.Order.Contracts.Admin;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Cross-module read through Order Contracts only; Order owns the normalized query and source transaction.</summary>
internal sealed class CampaignCustomerMatchingSource(IAdminCustomerSelectionSource source) : ICampaignCustomerMatchingSource
{
    public IAsyncEnumerable<Guid> ReadAdminMatches(CampaignCustomerEditScope scope,
        CampaignCustomerAdminDirectoryGrant grant, GridQueryRequest request, CancellationToken token)
    {
        RequireAdminGrant(scope, grant);
        if (request is null) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return source.ReadMatchingCustomerUserIdsAsync(request, token);
    }

    internal static void RequireAdminGrant(CampaignCustomerEditScope scope, CampaignCustomerAdminDirectoryGrant grant)
    {
        if (scope is null || scope.Campaign is null || scope.Campaign.CallerSellerId is not null
            || scope.ActorUserId == Guid.Empty || grant is null || grant.ActorUserId != scope.ActorUserId)
            throw new ContractOperationException(PromotionErrorCodes.Missing);
    }
}
