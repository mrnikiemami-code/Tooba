using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>Relational operand owned by a single per-product qualification node.</summary>
public sealed class PromotionConditionProductQuantity
{
    private PromotionConditionProductQuantity() { }

    /// <summary>Owning condition identity.</summary>
    public Guid NodeId { get; private set; }
    /// <summary>Distinct eligible product identity.</summary>
    public Guid ProductId { get; private set; }
    /// <summary>Positive exact minimum number of units.</summary>
    public int RequiredQuantity { get; private set; }

    /// <summary>Builds normalized rows only for the new typed family.</summary>
    public static IReadOnlyList<PromotionConditionProductQuantity> CreateRows(
        PromotionConditionNode node, PromotionProductQuantityOperands operands)
    {
        if (node.PredicateFamily != PromotionConditionNode.ProductQuantityFamily || operands is null)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        operands.RequireValid();
        return operands.Rows.OrderBy(x => x.ProductId).Select(x => new PromotionConditionProductQuantity
        {
            NodeId = node.NodeId, ProductId = x.ProductId, RequiredQuantity = x.RequiredQuantity
        }).ToArray();
    }
}
