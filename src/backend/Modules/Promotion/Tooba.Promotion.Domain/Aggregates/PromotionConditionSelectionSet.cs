using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Stable, version-owned set identity for direct static Product/Variant/Offer/Brand/Category/Seller membership.
/// The set owns its count and revision; the node count is retained only as a same-transaction grid projection.
/// </summary>
public sealed class PromotionConditionSelectionSet
{
    public const int MaximumStaticMembers = 500_000;

    private PromotionConditionSelectionSet() { }

    public Guid SelectionSetId { get; private set; }
    public Guid PromotionVersionId { get; private set; }
    public Guid NodeId { get; private set; }
    public short NodeDepth { get; private set; }
    public string ReferenceKind { get; private set; } = string.Empty;
    public int MemberCount { get; private set; }
    public long Revision { get; private set; }
    public int MaximumMembers { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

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
    }
}
