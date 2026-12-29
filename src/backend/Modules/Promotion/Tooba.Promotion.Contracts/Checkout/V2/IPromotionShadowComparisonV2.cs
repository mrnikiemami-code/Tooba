using Tooba.BuildingBlocks.Results;

namespace Tooba.Promotion.Contracts.Checkout.V2;

/// <summary>Internal diagnostic comparison only; never a checkout decision or authorization.</summary>
public enum PromotionShadowStatus { NotComparable = 0, Compared }
public enum PromotionShadowReason { None = 0, MissingVerifiedFacts, BaselineMismatch, InvalidCapture, ResourceLimit }

[Flags]
public enum PromotionShadowDifferences
{
    None = 0, Decision = 1, Amount = 2, LineAttribution = 4, LegacyRejection = 8, AdditionalRewardDimension = 16
}

/// <summary>Observed differences on the same captured baseline. Schema0 lacks individual funding
/// shares and reversal routes; even zero observed differences cannot certify economic parity.</summary>
public sealed record PromotionShadowAssessment(PromotionShadowStatus Status, PromotionShadowReason Reason,
    PromotionShadowDifferences Differences = PromotionShadowDifferences.None)
{
    public bool FundingParityProved => false;
}

public sealed record ComparePromotionShadowRequest(ReservePromotionClaimRequest Selection,
    PromotionAcceptedReserveIdentity Expected)
{
    public override string ToString() => nameof(ComparePromotionShadowRequest);
}

/// <summary>Server-only diagnostic owner/runner port. Reads owner-captured evidence, never reserves,
/// publishes, issues a coupon, switches the live path or performs a second schema0 evaluation.</summary>
public interface IPromotionShadowComparisonV2
{
    Task<Result<PromotionShadowAssessment>> CompareAsync(ComparePromotionShadowRequest request, CancellationToken token);
}
