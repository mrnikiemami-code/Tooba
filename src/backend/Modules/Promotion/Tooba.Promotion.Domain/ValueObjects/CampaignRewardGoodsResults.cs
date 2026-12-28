namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Calculation outcome, separate from S12 eligibility and S14 admission.</summary>
public enum CampaignRewardGoodsStatus
{
    /// <summary>A positive proposal was calculated.</summary>
    Calculated,
    /// <summary>No award resulted from valid terms.</summary>
    NoAward,
    /// <summary>The calculation is blocked by unproven context.</summary>
    Blocked,
    /// <summary>The calculation terms or arithmetic are invalid.</summary>
    Invalid
}

/// <summary>Exact paid-line provenance. Quantities use QuantityPrecision, never a count of lines.
/// Covered quantities are calculation evidence only, not a stock or exclusivity claim.</summary>
public sealed record CampaignRewardGoodsLine(Guid LineId, Guid SellerId, Guid PriceId, Guid? OfferId,
    Guid? ProductId, ScopedBundleKey? Bundle, int QuantityPrecision, long MatchedQuantityScaled,
    long ConsumedQuantityScaled, long OriginalBaseMinor, long PreBenefitMinor, long DiscountMinor,
    long RemainingMinor);

/// <summary>A tax-exclusive goods-only calculation. Exact fractions describe the pre-rounding math;
/// actual money fields are bounded integer minor units.</summary>
public sealed record CampaignRewardGoodsCalculation(string Currency, int CurrencyScale,
    long OriginalEligibleBaseMinor, long PreBenefitMinor, CampaignRewardFraction ConsumedBase,
    CampaignRewardFraction RawMinor, long? MoneyCapMinor, bool MoneyCapApplied, bool BaseCapped,
    long? Repetitions, long DiscountMinor, long PostBenefitMinor, IReadOnlyList<CampaignRewardGoodsLine> Lines,
    long? AvailableRepetitions = null, bool RepeatCapApplied = false, CampaignRewardFraction? RequestedRawMinor = null);

/// <summary>Independent diagnostic proposal. A blocked or invalid result has no financial result.
/// Even Calculated is not an authorization to spend, settle, claim, or combine benefits.</summary>
public sealed record CampaignRewardGoodsProposal(Guid BenefitId, CampaignRewardGoodsStatus Status,
    string Reason, CampaignRewardGoodsCalculation? Calculation, IReadOnlyList<string> ExecutionGates)
{
    /// <summary>Gets a value indicating that S14 composition is required.</summary>
    public bool RequiresComposition => true;
}
