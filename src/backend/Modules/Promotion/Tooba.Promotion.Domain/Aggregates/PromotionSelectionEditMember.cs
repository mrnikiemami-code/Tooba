using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>One staged override against a selection set; absence means inherit the base membership.</summary>
public sealed class PromotionSelectionEditMember
{
    private PromotionSelectionEditMember() { }

/// <summary>Promotion customer selection public member.</summary>
    public Guid SessionId { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public Guid ReferenceId { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public bool IsSelected { get; private set; }

/// <summary>Promotion customer selection public member.</summary>
    public static PromotionSelectionEditMember Create(Guid sessionId, Guid referenceId, bool isSelected)
    {
        if (sessionId == Guid.Empty || referenceId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new PromotionSelectionEditMember { SessionId = sessionId, ReferenceId = referenceId, IsSelected = isSelected };
    }

/// <summary>Promotion customer selection public member.</summary>
    public void SetSelected(bool value) => IsSelected = value;
}
