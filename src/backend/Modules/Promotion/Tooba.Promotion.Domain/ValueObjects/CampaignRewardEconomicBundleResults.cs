namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Exact versioned component identity, quantity policy and owner availability; never a paid line.</summary>
public sealed record CampaignRewardEconomicBundleComponent(Guid OfferId, Guid VariantId, Guid SellerId,
    decimal RequiredQuantity, CampaignRewardQuantityFact QuantityPolicy, decimal AvailableQuantity);

/// <summary>Request-local exact all-of owner proof. Full cart demand includes paid parent-bundle
/// component demand, not just this campaign's matched scope. No held-stock add-back is assumed.</summary>
public sealed record CampaignRewardEconomicBundleProof(ScopedBundleKey Key, Guid SellerId, string Market,
    string Currency, string CompositionFingerprint, bool Complete, long MaximumCompleteBundleUnits,
    IReadOnlyList<CampaignRewardEconomicBundleComponent> Components,
    IReadOnlyDictionary<Guid, decimal>? FullPaidOfferDemand);

/// <summary>Exact paid component consumption and allocated savings.</summary>
public sealed record CampaignRewardEconomicBundleConsumption(Guid OfferId, Guid PriceId, int QuantityPrecision,
    long RequiredQuantityScaled, long ConsumedQuantityScaled, CampaignRewardFraction RawBaseMinor,
    long DiscountMinor);

/// <summary>Independent proposal: the header special total is not another discount line.
/// Consumed lines constitute the incompatibility footprint for S14, not a reservation.</summary>
public sealed record CampaignRewardEconomicBundleCalculation(ScopedBundleKey Key, Guid SellerId,
    string CompositionFingerprint, string Currency, int CurrencyScale, long EligibleBaseMinor,
    long AvailableCompleteUnits, long StockCompleteUnits, long SelectedCompleteUnits, long SpecialPriceMinor,
    long SpecialTotalMinor, CampaignRewardFraction RawConsumedBaseMinor, CampaignRewardFraction RawSavingsMinor,
    long DiscountMinor, long PostBenefitMinor, long? CountCap, long? MoneyCapMinor,
    IReadOnlyList<CampaignRewardEconomicBundleConsumption> Components, IReadOnlyList<CampaignRewardGoodsLine> Lines);

/// <summary>Independent bundle result with a calculation only when available and valid.</summary>
public sealed record CampaignRewardEconomicBundleProposal(Guid BenefitId, CampaignRewardGoodsStatus Status,
    string Reason, CampaignRewardEconomicBundleCalculation? Calculation, IReadOnlyList<string> ExecutionGates)
{
    /// <summary>True because the independent proposal is not an admitted selected plan.</summary>
    public bool RequiresComposition => true;
}
