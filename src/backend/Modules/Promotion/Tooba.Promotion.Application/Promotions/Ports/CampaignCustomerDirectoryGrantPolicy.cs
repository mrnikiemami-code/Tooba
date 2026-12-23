using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Checks actor, campaign, caller seller and authorized population before any directory read or mutation.</summary>
public static class CampaignCustomerDirectoryGrantPolicy
{
    public static void Require(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant)
    {
        if (scope is null || scope.Campaign is null || scope.Campaign.CampaignId == Guid.Empty
            || scope.ActorUserId == Guid.Empty || scope.Campaign.CallerSellerId == Guid.Empty
            || scope.Campaign.OwnerSellerId == Guid.Empty
            || grant is null || grant.ActorUserId != scope.ActorUserId || grant.CampaignId != scope.Campaign.CampaignId
            || grant.SellerPartyId == Guid.Empty
            || (scope.Campaign.CallerSellerId is { } caller && grant.SellerPartyId != caller)
            || (scope.Campaign.OwnerSellerId is { } owner && grant.SellerPartyId != owner)
            || (grant.SellerPartyId is not null && grant.Market is null)
            || (grant.Market is not null && (string.IsNullOrWhiteSpace(grant.Market)
                || grant.Market.Length > 16 || grant.Market != grant.Market.Trim())))
            throw new ContractOperationException(PromotionErrorCodes.Missing);
    }

    public static void RequireCampaignOwner(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant,
        Guid? actualOwnerSellerId)
    {
        Require(scope, grant);
        // A platform campaign may use an explicitly authorized market restriction but never a seller-only grant.
        // A seller campaign must always use its exact owner seller, including when edited by an admin.
        if (grant.SellerPartyId != actualOwnerSellerId)
            throw new ContractOperationException(PromotionErrorCodes.Missing);
    }
}
