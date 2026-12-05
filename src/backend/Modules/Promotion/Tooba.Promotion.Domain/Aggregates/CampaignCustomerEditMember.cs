using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>Only changes relative to base membership are persisted; absence inherits the base.</summary>
public sealed class CampaignCustomerEditMember
{
    private CampaignCustomerEditMember() { }
    public Guid SessionId { get; private set; }
    public Guid CustomerUserId { get; private set; }
    public bool IsSelected { get; private set; }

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
