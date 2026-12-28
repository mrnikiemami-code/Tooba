namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Arithmetic-only tier proposal before exact paid-line allocation and owner fences.
/// ActualMinor is the capped component proposal, not a grant, payable or commitment.</summary>
public sealed record CampaignRewardTierComponent(Guid ComponentId, string Kind, CampaignRewardFraction RawMinor,
    long RoundedMinor, long? ComponentCapMinor, long AfterComponentCapMinor, long AfterTierCapMinor, long ActualMinor);

/// <summary>One reached frozen gift row. Quantity and count cap remain authored intent;
/// no stock, quantity conversion, replacement, valuation or fulfillment is asserted.</summary>
public sealed record CampaignRewardTierGiftIntent(Guid RowId, decimal Quantity, string Kind, long? CountCap,
    decimal? ProposedQuantity, string? Blocker = null);

/// <summary>Reached frozen tier with exact covered interval, components and gift intents.</summary>
public sealed record CampaignRewardReachedTier(Guid TierId, long FromScaled, long ToScaled, long CoveredScaled,
    long? TierMoneyCapMinor, IReadOnlyList<CampaignRewardTierComponent> Components,
    IReadOnlyList<CampaignRewardTierGiftIntent> GiftIntents);

/// <summary>Arithmetic-only reached-tier proposal and aggregate capped amount.</summary>
public sealed record CampaignRewardTierCalculation(Guid BenefitId, string Basis, string Mode,
    short? QuantityPrecision, long ValueScaled, long EligibleBaseMinor, long? BenefitMoneyCapMinor,
    long ProposedMoneyMinor, IReadOnlyList<CampaignRewardReachedTier> ReachedTiers,
    bool RequiresQuantityAllocationPolicy)
{
    /// <summary>True because the independent proposal is not an admitted selected plan.</summary>
    public bool RequiresComposition => true;
}

/// <summary>Component attribution of actual capped money to one paid line. Positive rows only.</summary>
public sealed record CampaignRewardTierLineShare(Guid TierId, Guid ComponentId, Guid LineId, long Minor);

/// <summary>Matched paid identity and actual capped line discount, without a physical consumption claim.</summary>
public sealed record CampaignRewardTierPaidLine(Guid LineId, Guid SellerId, Guid PriceId, Guid? OfferId,
    Guid? ProductId, ScopedBundleKey? Bundle, int QuantityPrecision, long MatchedQuantityScaled,
    long BasisMinor, long DiscountMinor, long PostBenefitMinor);

/// <summary>One independent, exact scoped diagnostic; no claim, funding or gift fulfillment.</summary>
public sealed record CampaignRewardTierScopedCalculation(string Currency, int CurrencyScale,
    CampaignRewardTierCalculation Tier, long PostBenefitMinor, IReadOnlyList<CampaignRewardTierPaidLine> Lines,
    IReadOnlyList<CampaignRewardTierLineShare> ComponentLines);

/// <summary>Blocked/invalid results contain no scoped calculation. Even calculated is not admitted.</summary>
public sealed record CampaignRewardTierProposal(Guid BenefitId, CampaignRewardGoodsStatus Status,
    string Reason, CampaignRewardTierScopedCalculation? Calculation, IReadOnlyList<string> ExecutionGates)
{
    /// <summary>True because the independent proposal is not an admitted selected plan.</summary>
    public bool RequiresComposition => true;
}
