using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>Economic campaign authoring identity; not merchandising or an executable rule.</summary>
public sealed class CommercialCampaign
{
    private CommercialCampaign() { }

/// <summary>Promotion domain public member.</summary>
    public Guid CampaignId { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public Guid? SellerPartyId { get; private set; }
/// <summary>Explicit market scope of the campaign; typed customer targeting resolves references here only.</summary>
    public string? Market { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public string Name { get; private set; } = "";
/// <summary>Promotion domain public member.</summary>
    public DateTimeOffset EffectiveFrom { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public DateTimeOffset? EffectiveTo { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public long Revision { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
/// <summary>Promotion domain public member.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

/// <summary>Promotion domain public member.</summary>
    public static CommercialCampaign CreateDraft(Guid id, Guid? owner, string name,
        DateTimeOffset from, DateTimeOffset? to, DateTimeOffset now, string? market = null)
    {
        if (id == Guid.Empty || owner == Guid.Empty || string.IsNullOrWhiteSpace(name)
            || name.Trim().Length > 256 || (to is not null && to <= from)
            || !IsMarket(market))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        return new CommercialCampaign
        {
            CampaignId = id, SellerPartyId = owner, Name = name.Trim(), EffectiveFrom = from,
            EffectiveTo = to, Market = market, Revision = 1, CreatedAt = now, UpdatedAt = now
        };
    }

    /// <summary>
    /// Binds a not-yet-scoped campaign to the effective market at the first typed customer-target save.
    /// A later save under a different market is rejected; an already-bound campaign keeps its market.
    /// </summary>
    public bool BindMarket(string? market)
    {
        if (!IsMarket(market)) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (Market is not null) return string.Equals(Market, market, StringComparison.Ordinal);
        Market = market;
        return true;
    }

    private static bool IsMarket(string? market) =>
        market is null || (market.Length is > 0 and <= 16 && market == market.Trim());

/// <summary>Promotion domain public member.</summary>
    public void AdvanceRevision(long expectedRevision, DateTimeOffset now)
    {
        if (expectedRevision != Revision || Revision == long.MaxValue)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        Revision++;
        UpdatedAt = now;
    }

    /// <summary>Creation retry is bound to the original owner and immutable creation payload.</summary>
    public void RequireCreationReplay(Guid? owner, string name, DateTimeOffset from, DateTimeOffset? to)
    {
        if (SellerPartyId != owner)
            throw new ContractOperationException(PromotionErrorCodes.Missing);
        if (!string.Equals(Name, name.Trim(), StringComparison.Ordinal) || EffectiveFrom != from || EffectiveTo != to)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
    }

    /// <summary>The persisted owner and validity, not caller-supplied rule metadata, govern child creation.</summary>
    public PromotionDefinition CreateRuleDraft(Guid ruleId, string name, DateTimeOffset now) =>
        PromotionDefinition.CreateCampaignRuleDraft(ruleId, name, this, now);
}
