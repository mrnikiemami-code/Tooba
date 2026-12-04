using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>Economic campaign authoring identity; not merchandising or an executable rule.</summary>
public sealed class CommercialCampaign
{
    private CommercialCampaign() { }

    public Guid CampaignId { get; private set; }
    public Guid? SellerPartyId { get; private set; }
    public string Name { get; private set; } = "";
    public DateTimeOffset EffectiveFrom { get; private set; }
    public DateTimeOffset? EffectiveTo { get; private set; }
    public long Revision { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static CommercialCampaign CreateDraft(Guid id, Guid? owner, string name,
        DateTimeOffset from, DateTimeOffset? to, DateTimeOffset now)
    {
        if (id == Guid.Empty || owner == Guid.Empty || string.IsNullOrWhiteSpace(name)
            || name.Trim().Length > 256 || (to is not null && to <= from))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        return new CommercialCampaign
        {
            CampaignId = id, SellerPartyId = owner, Name = name.Trim(), EffectiveFrom = from,
            EffectiveTo = to, Revision = 1, CreatedAt = now, UpdatedAt = now
        };
    }

    public void AdvanceRevision(long expectedRevision, DateTimeOffset now)
    {
        if (expectedRevision != Revision || Revision == long.MaxValue)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        Revision++;
        UpdatedAt = now;
    }

    /// <summary>The persisted owner and validity, not caller-supplied rule metadata, govern child creation.</summary>
    public PromotionDefinition CreateRuleDraft(Guid ruleId, string name, DateTimeOffset now) =>
        PromotionDefinition.CreateCampaignRuleDraft(ruleId, name, this, now);
}
