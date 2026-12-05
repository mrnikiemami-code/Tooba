using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>Only changes relative to base membership are persisted; absence inherits the base.</summary>
public sealed class CampaignCustomerEditMember
{
    private CampaignCustomerEditMember() { }
/// <summary>Promotion domain public member.</summary>
    public Guid SessionId { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public Guid CustomerUserId { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public bool IsSelected { get; private set; }

/// <summary>Promotion domain public member.</summary>
    public static CampaignCustomerEditMember Create(CampaignCustomerEditSession session, Guid customerUserId, bool selected)
    {
        if (session is null || session.SessionId == Guid.Empty || customerUserId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignCustomerEditMember
        {
            SessionId = session.SessionId, CustomerUserId = customerUserId, IsSelected = selected
        };
    }
}
