using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Owner-local tree changes. All requests carry an already authorized draft scope.</summary>
public interface IPromotionConditionTreeStore
{
    Task<PromotionConditionNodeReceipt> AppendAsync(PromotionMembershipScope scope, Guid versionId,
        Guid parentId, long expectedRevision, PromotionConditionNodeInput input, CancellationToken token);
    Task<PromotionConditionNodePage> ReadChildrenAsync(PromotionMembershipScope scope, Guid versionId,
        Guid parentId, int page, int pageSize, CancellationToken token);
}

public sealed record PromotionConditionNodeInput(string? GroupOperator, string? TargetFact,
    string? ComparisonOperator, bool IncludeDescendants, PromotionScalarOperands? Scalar = null, PromotionReferenceSetOperands? ReferenceSet = null, PromotionQualifyingQuantityOperands? QualifyingQuantity = null);

public sealed record PromotionConditionNodeView(Guid NodeId, Guid? ParentNodeId, short Depth,
    int SortOrder, string NodeKind, string? GroupOperator, string? PredicateFact,
    string? ComparisonOperator, bool IncludeDescendants, int MemberCount, Guid? SelectionSetId = null, long? SelectionSetRevision = null,
    PromotionScalarOperands? Scalar = null, PromotionReferenceSetOperands? ReferenceSet = null, PromotionQualifyingQuantityOperands? QualifyingQuantity = null);

public sealed record PromotionConditionNodeReceipt(PromotionConditionNodeView Node, long Revision);
public sealed record PromotionConditionNodePage(IReadOnlyList<PromotionConditionNodeView> Rows, int TotalCount, long Revision);
