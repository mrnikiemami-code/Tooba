using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>One staged override against a selection set; absence means inherit the base membership.</summary>
public sealed class PromotionSelectionEditMember
{
    private PromotionSelectionEditMember() { }

    public Guid SessionId { get; private set; }
    public Guid ReferenceId { get; private set; }
    public bool IsSelected { get; private set; }

    public static PromotionSelectionEditMember Create(Guid sessionId, Guid referenceId, bool isSelected)
    {
        if (sessionId == Guid.Empty || referenceId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new PromotionSelectionEditMember { SessionId = sessionId, ReferenceId = referenceId, IsSelected = isSelected };
    }

    public void SetSelected(bool value) => IsSelected = value;
}
