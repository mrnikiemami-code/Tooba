using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>One known-buyer User ID; no foreign Order or Party database relationship.</summary>
public sealed class CampaignCustomerSelectionMember
{
    private CampaignCustomerSelectionMember() { }
/// <summary>Promotion domain public member.</summary>
    public Guid SelectionSetId { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public Guid CustomerUserId { get; private set; }

/// <summary>Promotion domain public member.</summary>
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
