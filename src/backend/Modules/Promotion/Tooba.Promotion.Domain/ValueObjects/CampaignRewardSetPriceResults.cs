namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Exact native special-price consumption for a single proven paid economic group.
/// All amounts are unrounded rational minor units. Only the eventual aggregate may undergo
/// award rounding and actual paid-line capacity validation. This is not a grant or payable.</summary>
public sealed record CampaignRewardSetPriceStepSelection(long AvailableQuantityScaled, long StepScaled,
    int QuantityPrecision, long BaseUnitMinor, long SpecialUnitMinor, long ConsumedQuantityScaled,
    CampaignRewardFraction RawBaseMinor, CampaignRewardFraction RawSpecialMinor, CampaignRewardFraction RawSavingsMinor,
    bool QuantityCapApplied, bool MoneyCapApplied, string Reason);
