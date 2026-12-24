using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Stable, version-owned set identity for direct static Product/Variant/Offer/Brand/Category/Seller membership.
/// The set owns its count and revision; the node count is retained only as a same-transaction grid projection.
/// </summary>
public sealed class PromotionConditionSelectionSet
{
/// <summary>Promotion customer selection public member.</summary>
    public const int MaximumStaticMembers = 500_000;

    private PromotionConditionSelectionSet() { }

/// <summary>Promotion customer selection public member.</summary>
    public Guid SelectionSetId { get; private set; }
    /// <summary>Origin of a copied item-scope snapshot; never its condition-owned primary key.</summary>
    public Guid? AdoptedItemScopeSetId { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public Guid PromotionVersionId { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public Guid NodeId { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public short NodeDepth { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public string ReferenceKind { get; private set; } = string.Empty;
/// <summary>Promotion customer selection public member.</summary>
    public int MemberCount { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public long Revision { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public int MaximumMembers { get; private set; }
/// <summary>Promotion customer selection public member.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

/// <summary>Promotion customer selection public member.</summary>
    public static PromotionConditionSelectionSet Create(Guid id, PromotionConditionNode node, DateTimeOffset now)
    {
        if (id == Guid.Empty || node is null || !node.IsMembershipPredicate
            || string.IsNullOrWhiteSpace(node.MembershipReferenceFact))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        var maximum = node.IsDirectTarget && node.IsSingleton ? 1 : MaximumStaticMembers;
        return new PromotionConditionSelectionSet
        {
            SelectionSetId = id,
            PromotionVersionId = node.PromotionVersionId,
            NodeId = node.NodeId,
            NodeDepth = node.Depth,
            ReferenceKind = node.MembershipReferenceFact!,
            MemberCount = node.MemberCount,
            Revision = 1,
            MaximumMembers = maximum,
            CreatedAt = now
        };
    }

/// <summary>Promotion customer selection public member.</summary>
    public void ApplyDelta(long expectedRevision, int added, int removed)
    {
        if (Revision != expectedRevision || Revision == long.MaxValue || added < 0 || removed < 0
            || removed > MemberCount || added > int.MaxValue - (MemberCount - removed))
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);

        var next = MemberCount - removed + added;
        if (next < 0 || next > MaximumMembers)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        MemberCount = next;
        Revision++;
        // Direct edits no longer represent the committed source set at its original revision.
        AdoptedItemScopeSetId = null;
    }

    /// <summary>
    /// Copies an already committed item-scope snapshot. Each condition owns a distinct key;
    /// the source id and source revision are retained for lossless readback.
    /// </summary>
    public static PromotionConditionSelectionSet Adopt(Guid conditionSetId, Guid adoptedSetId, PromotionConditionNode node,
        int memberCount, long revision, DateTimeOffset now)
    {
        if (conditionSetId == Guid.Empty || adoptedSetId == Guid.Empty || conditionSetId == adoptedSetId
            || node is null || !node.IsMembershipPredicate
            || string.IsNullOrWhiteSpace(node.MembershipReferenceFact))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (memberCount < 0 || memberCount > MaximumStaticMembers || revision < 1
            || (node.IsDirectTarget && node.IsSingleton && memberCount > 1))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        return new PromotionConditionSelectionSet
        {
            SelectionSetId = conditionSetId,
            AdoptedItemScopeSetId = adoptedSetId,
            PromotionVersionId = node.PromotionVersionId,
            NodeId = node.NodeId,
            NodeDepth = node.Depth,
            ReferenceKind = node.MembershipReferenceFact!,
            MemberCount = memberCount,
            Revision = revision,
            MaximumMembers = node.IsDirectTarget && node.IsSingleton ? 1 : MaximumStaticMembers,
            CreatedAt = now
        };
    }
}
