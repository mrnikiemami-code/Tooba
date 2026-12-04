using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// عضو مستقیم یک شرط نسخه‌دار. شناسهٔ مرجع متعلق به ماژول مالک است؛
/// هیچ برچسب محلی یا شناسهٔ خارجی به‌عنوان FK بین ماژول‌ها ذخیره نمی‌شود.
/// </summary>
public sealed class PromotionConditionMember
{
    private PromotionConditionMember() { }
    public Guid NodeId { get; private set; }
    public Guid ReferenceId { get; private set; }

    public static PromotionConditionMember Create(PromotionConditionNode node, Guid referenceId)
    {
        if (!node.IsMembershipPredicate || referenceId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new PromotionConditionMember { NodeId = node.NodeId, ReferenceId = referenceId };
    }
}
