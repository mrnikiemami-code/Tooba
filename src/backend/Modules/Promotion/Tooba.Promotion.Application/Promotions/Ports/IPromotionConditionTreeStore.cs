using Tooba.Promotion.Domain.ValueObjects;
using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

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
    Guid? SelectionSetId = null, long? SelectionSetRevision = null, int? SelectionSetMemberCount = null,
    PromotionProductQuantityOperands? ProductQuantities = null, PromotionSalePriceTerm? SalePrice = null,
    PromotionBundleRevisionOperands? BundleRevisions = null);

public sealed record PromotionConditionReplacementInput(string Locale, PromotionConditionReplacementNode Root)
{
    // Only the owning workspace command supplies these proposed material terms. Direct HTTP
    // callers cannot set them; standalone replacements use the persisted campaign contract.
    [System.Text.Json.Serialization.JsonIgnore]
    public string? WorkspaceCurrency { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? WorkspaceMarket { get; init; }
}

/// <summary>Exact authored monetary decimal wire values. Domain retains numeric operands; JSON must not round through JavaScript Number.</summary>
public sealed record PromotionSalePriceTerm(string Operator, string Threshold, string? UpperThreshold, string Currency)
{
    public PromotionSalePriceOperands ToDomain()
    {
        if (!PromotionSalePriceOperands.TryReadThreshold(Threshold, out var threshold))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        decimal? upper = null;
        if (UpperThreshold is not null)
        {
            if (!PromotionSalePriceOperands.TryReadThreshold(UpperThreshold, out var end))
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            upper = end;
        }
        var result = new PromotionSalePriceOperands(Operator, threshold, upper, Currency);
        result.RequireValid(Currency);
        return result;
    }

    public static PromotionSalePriceTerm FromDomain(PromotionSalePriceOperands value) =>
        new(value.Operator, value.Threshold.ToString("G29", CultureInfo.InvariantCulture),
            value.UpperThreshold?.ToString("G29", CultureInfo.InvariantCulture), value.Currency);

    public static PromotionSalePriceTerm FromStored(string op, decimal threshold, decimal? upper, string currency) =>
        FromDomain(new PromotionSalePriceOperands(op, threshold, upper, currency));
}

public sealed record PromotionConditionTreeSnapshot(Guid RootNodeId, int NodeCount, long Revision, string? ItemScopeMarket = null);

public sealed record PromotionConditionNodeInput(string? GroupOperator, string? TargetFact,
    string? ComparisonOperator, bool IncludeDescendants, PromotionScalarOperands? Scalar = null, PromotionReferenceSetOperands? ReferenceSet = null, PromotionQualifyingQuantityOperands? QualifyingQuantity = null,
    PromotionProductQuantityOperands? ProductQuantities = null, PromotionSalePriceTerm? SalePrice = null);

public sealed record PromotionConditionNodeView(Guid NodeId, Guid? ParentNodeId, short Depth,
    int SortOrder, string NodeKind, string? GroupOperator, string? PredicateFact,
    string? ComparisonOperator, bool IncludeDescendants, int MemberCount, Guid? SelectionSetId = null, long? SelectionSetRevision = null,
    PromotionScalarOperands? Scalar = null, PromotionReferenceSetOperands? ReferenceSet = null, PromotionQualifyingQuantityOperands? QualifyingQuantity = null,
    Guid? AdoptedItemScopeSetId = null, PromotionProductQuantityOperands? ProductQuantities = null, PromotionSalePriceTerm? SalePrice = null,
    PromotionBundleRevisionOperands? BundleRevisions = null);

public sealed record PromotionConditionNodeReceipt(PromotionConditionNodeView Node, long Revision);
public sealed record PromotionConditionNodePage(IReadOnlyList<PromotionConditionNodeView> Rows, int TotalCount, long Revision);
