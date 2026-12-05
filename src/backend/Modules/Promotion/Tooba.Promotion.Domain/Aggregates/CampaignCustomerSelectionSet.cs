using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>Campaign-owned direct customer membership for one stable criterion, independent of rule versions.</summary>
public sealed class CampaignCustomerSelectionSet
{
/// <summary>Promotion domain public member.</summary>
    public const int MaximumMembers = 500_000;
/// <summary>Promotion domain public member.</summary>
    public const string Include = "include";
/// <summary>Promotion domain public member.</summary>
    public const string Exclude = "exclude";

    private CampaignCustomerSelectionSet() { }

/// <summary>Promotion domain public member.</summary>
    public Guid SelectionSetId { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public Guid CampaignId { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public Guid CriterionId { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public string Side { get; private set; } = string.Empty;
/// <summary>Promotion domain public member.</summary>
    public int MemberCount { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public long Revision { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

/// <summary>Promotion domain public member.</summary>
    public static CampaignCustomerSelectionSet Create(Guid id, CommercialCampaign campaign,
        string side, Guid criterionId, DateTimeOffset now)
    {
        if (id == Guid.Empty || campaign is null || campaign.CampaignId == Guid.Empty
            || criterionId == Guid.Empty || (side != Include && side != Exclude))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        return new CampaignCustomerSelectionSet
        {
            SelectionSetId = id, CampaignId = campaign.CampaignId, CriterionId = criterionId,
            Side = side, MemberCount = 0, Revision = 1, CreatedAt = now
        };
    }

    /// <summary>
    /// Apply actual distinct inserted/deleted counts, not request counts. Store must commit membership
    /// and campaign revision atomically. A confirmed large edit may exceed the per-request batch bound.
    /// </summary>
    public void ApplyCommittedDelta(long expectedRevision, int added, int removed)
    {
        if (Revision != expectedRevision || Revision == long.MaxValue)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        if (added < 0 || removed < 0 || removed > MemberCount)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        var next = (long)MemberCount - removed + added;
        if (next > MaximumMembers)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        MemberCount = (int)next;
        Revision++;
    }
}
