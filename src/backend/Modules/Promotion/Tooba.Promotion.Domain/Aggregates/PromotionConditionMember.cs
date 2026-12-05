using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Normalized static membership row. It references a Promotion-owned selection set only;
/// external Product/Offer identities are values, never cross-module foreign keys.
/// </summary>
public sealed class PromotionConditionMember
{
    private PromotionConditionMember() { }
/// <summary>Promotion domain public member.</summary>
    public Guid SelectionSetId { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public Guid ReferenceId { get; private set; }

/// <summary>Promotion domain public member.</summary>
    public static PromotionConditionMember Create(PromotionConditionSelectionSet set, Guid referenceId)
    {
        if (set is null || referenceId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new PromotionConditionMember { SelectionSetId = set.SelectionSetId, ReferenceId = referenceId };
    }
}
