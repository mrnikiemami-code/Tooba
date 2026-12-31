namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Captured schema0 results from the real Order invocation, not caller input or a new legacy evaluation.
/// The owner producer must prove the exact original scope, evaluation time and paid material independently.
/// No raw coupon, display names, personal information or arbitrary rejection text is retained.</summary>
public sealed record CampaignLegacyShadowCapture(CampaignPlanHeader Header, DateTimeOffset EvaluatedAt,
    string InvocationBaselineFingerprint, string PaidMaterialFingerprint, long OriginalShippingMinor,
    IReadOnlyList<CampaignLegacyShadowLine> Lines);

// Independent quote-purpose owner capture. It has no accepted Checkout/Intent
// identifiers and cannot be used as accepted shadow evidence.
/// <summary>Original owner-captured legacy quote comparison inputs; not accepted proof.</summary>
public sealed record CampaignLegacyQuoteShadowCapture(CampaignEconomicReadWindow Window, CampaignPlanSubject Subject,
    string RequestFingerprint, DateTimeOffset EvaluatedAt, string InvocationBaselineFingerprint,
    string PaidMaterialFingerprint, long OriginalShippingMinor, IReadOnlyList<CampaignLegacyShadowLine> Lines);

/// <summary>Original legacy line comparison data, without secrets or display text.</summary>
public sealed record CampaignLegacyShadowLine(Guid LineId, Guid SellerId, Guid PriceId, long ScaledQuantity,
    long OriginalMinor, long DiscountMinor, long RemainingMinor,
    IReadOnlyList<Guid> AppliedPromotionIds, bool HasRejection);
