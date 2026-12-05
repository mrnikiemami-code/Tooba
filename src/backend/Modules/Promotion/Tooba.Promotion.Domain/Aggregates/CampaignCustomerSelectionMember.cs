using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>One known-buyer User ID; no foreign Order or Party database relationship.</summary>
public sealed class CampaignCustomerSelectionMember
{
    private CampaignCustomerSelectionMember() { }
    public Guid SelectionSetId { get; private set; }
    public Guid CustomerUserId { get; private set; }

    public static CampaignCustomerSelectionMember Create(CampaignCustomerSelectionSet set, Guid customerUserId)
    {
        if (set is null || set.SelectionSetId == Guid.Empty || customerUserId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        return new CampaignCustomerSelectionMember
        {
            SelectionSetId = set.SelectionSetId, CustomerUserId = customerUserId
        };
    }
}
