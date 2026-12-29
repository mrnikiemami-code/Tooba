namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Captured schema0 results from the real Order invocation, not caller input or a new legacy evaluation.
/// The owner producer must prove the exact original scope, evaluation time and paid material independently.
/// No raw coupon, display names, personal information or arbitrary rejection text is retained.</summary>
internal sealed record CampaignLegacyShadowCapture(CampaignPlanHeader Header, DateTimeOffset EvaluatedAt,
    string InvocationBaselineFingerprint, string PaidMaterialFingerprint, long OriginalShippingMinor,
    IReadOnlyList<CampaignLegacyShadowLine> Lines);

internal sealed record CampaignLegacyShadowLine(Guid LineId, Guid SellerId, Guid PriceId, long ScaledQuantity,
    long OriginalMinor, long DiscountMinor, long RemainingMinor,
    IReadOnlyList<Guid> AppliedPromotionIds, bool HasRejection);
