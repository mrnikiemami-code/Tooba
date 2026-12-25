using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    private static PromotionSalePriceOperands ReadSalePriceOperands(PromotionConditionNode node, string? expectedCurrency)
    {
        if (node.NodeKind != "predicate" || node.PredicateFamily != PromotionConditionNode.SalePriceFamily
            || node.PredicateFact != PromotionConditionNode.SalePriceFact || node.ParentNodeId is null
            || node.GroupOperator is not null || node.IncludeDescendants || node.MemberCount != 0
            || node.ScopeSellerId is not null || node.ValueAmount is not decimal threshold || node.ValueCurrency is null
            || node.ReferenceKind is not null || node.ReferenceCodes is not null || node.PaymentMethodIds is not null
            || node.ValueUnit is not null || node.HistoryWindow is not null || node.ValueWindowDays is not null
            || node.ValueDateFrom is not null || node.ValueDateTo is not null
            || node.ValueTimeFrom is not null || node.ValueTimeTo is not null || node.ComparisonOperator is null)
            throw ScopeRejected();
        var result = new PromotionSalePriceOperands(node.ComparisonOperator, threshold, node.ValueAmountUpper, node.ValueCurrency);
        if (!result.IsValidFor(expectedCurrency ?? result.Currency)) throw ScopeRejected();
        return result;
    }
}
