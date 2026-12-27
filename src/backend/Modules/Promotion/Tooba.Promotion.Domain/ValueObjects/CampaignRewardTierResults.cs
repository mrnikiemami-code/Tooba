namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Arithmetic-only tier proposal before exact paid-line allocation and owner fences.
/// ActualMinor is the capped component proposal, not a grant, payable or commitment.</summary>
public sealed record CampaignRewardTierComponent(Guid ComponentId, string Kind, CampaignRewardFraction RawMinor,
    long RoundedMinor, long? ComponentCapMinor, long AfterComponentCapMinor, long AfterTierCapMinor, long ActualMinor);

/// <summary>One reached frozen gift row. Quantity and count cap remain authored intent;
/// no stock, quantity conversion, replacement, valuation or fulfillment is asserted.</summary>
public sealed record CampaignRewardTierGiftIntent(Guid RowId, decimal Quantity, string Kind, long? CountCap);

public sealed record CampaignRewardReachedTier(Guid TierId, long FromScaled, long ToScaled, long CoveredScaled,
    long? TierMoneyCapMinor, IReadOnlyList<CampaignRewardTierComponent> Components,
    IReadOnlyList<CampaignRewardTierGiftIntent> GiftIntents);

public sealed record CampaignRewardTierCalculation(Guid BenefitId, string Basis, string Mode,
    short? QuantityPrecision, long ValueScaled, long EligibleBaseMinor, long? BenefitMoneyCapMinor,
    long ProposedMoneyMinor, IReadOnlyList<CampaignRewardReachedTier> ReachedTiers,
    bool RequiresQuantityAllocationPolicy)
{
    public bool RequiresComposition => true;
}
