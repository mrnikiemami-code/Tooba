namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Exact native special-price consumption for a single proven paid economic group.
/// All amounts are unrounded rational minor units. Only the eventual aggregate may undergo
/// award rounding and actual paid-line capacity validation. This is not a grant or payable.</summary>
public sealed record CampaignRewardSetPriceStepSelection(long AvailableQuantityScaled, long StepScaled,
    int QuantityPrecision, long BaseUnitMinor, long SpecialUnitMinor, long ConsumedQuantityScaled,
    CampaignRewardFraction RawBaseMinor, CampaignRewardFraction RawSpecialMinor, CampaignRewardFraction RawSavingsMinor,
    bool QuantityCapApplied, bool MoneyCapApplied, string Reason);

/// <summary>Request-local owner proof for every frozen target, in one exact commerce context.
/// Never assemble from a partial cart intersection or cache as a financial decision.</summary>
public sealed record CampaignRewardSetPriceMatrixProof(string Market, string Currency, bool Complete,
    IReadOnlyList<ScopedPriceOfferIdentity> Offers, IReadOnlyList<ScopedPriceBundleIdentity> Bundles);

/// <summary>Selected unit special-price group and its native step selection.</summary>
public sealed record CampaignRewardSetPriceGroup(Guid TargetId, Guid SellerId, Guid PriceId,
    Guid? OfferId, ScopedBundleKey? Bundle, CampaignRewardSetPriceStepSelection Selection);

/// <summary>Exact independent unit special-price proposal; no claim, funding or settlement.</summary>
public sealed record CampaignRewardSetPriceCalculation(string Currency, int CurrencyScale,
    long EligibleBaseMinor, long DiscountMinor, long PostBenefitMinor, CampaignRewardFraction RawSavingsMinor,
    long? MoneyCapMinor, CampaignRewardFraction? QuantityCap, IReadOnlyList<CampaignRewardSetPriceGroup> Groups,
    IReadOnlyList<CampaignRewardGoodsLine> Lines, CampaignRewardFraction? RequestedRawSavingsMinor = null);

/// <summary>Independent unit set-price proposal awaiting S14 composition.</summary>
public sealed record CampaignRewardSetPriceProposal(Guid BenefitId, CampaignRewardGoodsStatus Status,
    string Reason, CampaignRewardSetPriceCalculation? Calculation, IReadOnlyList<string> ExecutionGates)
{
    /// <summary>Gets a value indicating that S14 composition is required.</summary>
    public bool RequiresComposition => true;
}
