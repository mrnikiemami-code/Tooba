namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Points have no admitted monetary valuation. A positive proposed point award
/// must not enter the monetary budget as either a converted amount or a zero-cost award.</summary>
public enum CampaignRewardLoyaltyFundingStatus
{
    /// <summary>The owner has not supplied a monetary valuation for positive points.</summary>
    OwnerValuationUnproved,
    /// <summary>No funding is required for a zero-point award.</summary>
    NotRequiredForZeroAward
}

/// <summary>Independent integer points proposal, bound to the selected net merchandise.
/// There is deliberately no monetary cost, conversion rate, payable, or ledger field.</summary>
public sealed record CampaignRewardLoyaltyCalculation(CampaignRewardNetMerchandise Merchandise,
    long AwardPoints, long? CompletedIncrements, long? PointsCap,
    CampaignRewardLoyaltyFundingStatus FundingStatus);

/// <summary>Independent loyalty-points proposal bound to the exact scope.</summary>
public sealed record CampaignRewardLoyaltyProposal(CampaignRewardScopeStamp Scope, Guid BenefitId,
    CampaignRewardDeferredStatus Status, string Reason, CampaignRewardLoyaltyCalculation? Calculation,
    IReadOnlyList<string> ExecutionGates);
