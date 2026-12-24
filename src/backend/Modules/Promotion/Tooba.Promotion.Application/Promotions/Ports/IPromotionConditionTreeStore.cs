using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Owner-local tree changes. All requests carry an already authorized draft scope.</summary>
public interface IPromotionConditionTreeStore
{
    Task<PromotionConditionNodeReceipt> AppendAsync(PromotionMembershipScope scope, Guid versionId,
        Guid parentId, long expectedRevision, PromotionConditionNodeInput input, CancellationToken token);
    Task<PromotionConditionNodePage> ReadChildrenAsync(PromotionMembershipScope scope, Guid versionId,
        Guid parentId, int page, int pageSize, CancellationToken token);
    /// <summary>Reads one node of the draft tree (used for the root group and leaf refresh).</summary>
    Task<PromotionConditionNodeView> ReadNodeAsync(PromotionMembershipScope scope, Guid versionId,
        Guid nodeId, CancellationToken token);
    /// <summary>Atomically replaces the complete draft tree of one version (root group and descendants).</summary>
    Task<PromotionConditionTreeSnapshot> ReplaceAsync(PromotionMembershipScope scope, Guid versionId,
        long expectedRevision, PromotionConditionReplacementInput input, CancellationToken token);
}

public sealed record PromotionConditionReplacementNode(string? GroupOperator, string? TargetFact,
    string? ComparisonOperator, bool IncludeDescendants, PromotionScalarOperands? Scalar = null,
    PromotionReferenceSetOperands? ReferenceSet = null, PromotionQualifyingQuantityOperands? QualifyingQuantity = null,
    IReadOnlyList<Guid>? DirectReferenceIds = null,
    IReadOnlyList<PromotionConditionReplacementNode>? Children = null,
    // A committed server-owned item-scope selection set can be adopted instead of inlining ids, so a
    // 500k-member scope never has to be flattened into the request body or condition leaves.
    Guid? SelectionSetId = null, long? SelectionSetRevision = null, int? SelectionSetMemberCount = null);

public sealed record PromotionConditionReplacementInput(string Locale, PromotionConditionReplacementNode Root);

public sealed record PromotionConditionTreeSnapshot(Guid RootNodeId, int NodeCount, long Revision);

public sealed record PromotionConditionNodeInput(string? GroupOperator, string? TargetFact,
    string? ComparisonOperator, bool IncludeDescendants, PromotionScalarOperands? Scalar = null, PromotionReferenceSetOperands? ReferenceSet = null, PromotionQualifyingQuantityOperands? QualifyingQuantity = null);

public sealed record PromotionConditionNodeView(Guid NodeId, Guid? ParentNodeId, short Depth,
    int SortOrder, string NodeKind, string? GroupOperator, string? PredicateFact,
    string? ComparisonOperator, bool IncludeDescendants, int MemberCount, Guid? SelectionSetId = null, long? SelectionSetRevision = null,
    PromotionScalarOperands? Scalar = null, PromotionReferenceSetOperands? ReferenceSet = null, PromotionQualifyingQuantityOperands? QualifyingQuantity = null);

public sealed record PromotionConditionNodeReceipt(PromotionConditionNodeView Node, long Revision);
public sealed record PromotionConditionNodePage(IReadOnlyList<PromotionConditionNodeView> Rows, int TotalCount, long Revision);
