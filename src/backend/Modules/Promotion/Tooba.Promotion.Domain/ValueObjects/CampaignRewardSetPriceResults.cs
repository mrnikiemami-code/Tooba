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

/// <summary>گروه قیمت ثابت با هویت دقیق کالا یا بسته و انتخاب مراحل.</summary>
public sealed record CampaignRewardSetPriceGroup(Guid TargetId, Guid SellerId, Guid PriceId,
    Guid? OfferId, ScopedBundleKey? Bundle, CampaignRewardSetPriceStepSelection Selection);

/// <summary>Exact independent unit special-price proposal; no claim, funding or settlement.</summary>
public sealed record CampaignRewardSetPriceCalculation(string Currency, int CurrencyScale,
    long EligibleBaseMinor, long DiscountMinor, long PostBenefitMinor, CampaignRewardFraction RawSavingsMinor,
    long? MoneyCapMinor, CampaignRewardFraction? QuantityCap, IReadOnlyList<CampaignRewardSetPriceGroup> Groups,
    IReadOnlyList<CampaignRewardGoodsLine> Lines, CampaignRewardFraction? RequestedRawSavingsMinor = null);

/// <summary>پیشنهاد مستقل قیمت ثابت با نتیجه محاسبه و گیت‌ها.</summary>
public sealed record CampaignRewardSetPriceProposal(Guid BenefitId, CampaignRewardGoodsStatus Status,
    string Reason, CampaignRewardSetPriceCalculation? Calculation, IReadOnlyList<string> ExecutionGates)
{
    /// <summary>پیشنهاد قیمت ثابت نیازمند ترکیب نهایی است.</summary>
    public bool RequiresComposition => true;
}
