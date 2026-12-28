namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Points have no admitted monetary valuation. A positive proposed point award
/// must not enter the monetary budget as either a converted amount or a zero-cost award.</summary>
public enum CampaignRewardLoyaltyFundingStatus
{
    /// <summary>Positive points lack approved monetary valuation.</summary>
    OwnerValuationUnproved,
    /// <summary>Zero points need no funding valuation.</summary>
    NotRequiredForZeroAward,
}

/// <summary>Independent integer points proposal, bound to the selected net merchandise.
/// There is deliberately no monetary cost, conversion rate, payable, or ledger field.</summary>
public sealed record CampaignRewardLoyaltyCalculation(CampaignRewardNetMerchandise Merchandise,
    long AwardPoints, long? CompletedIncrements, long? PointsCap,
    CampaignRewardLoyaltyFundingStatus FundingStatus);

/// <summary>Independent points status without monetary or posting authorization.</summary>
public sealed record CampaignRewardLoyaltyProposal(CampaignRewardScopeStamp Scope, Guid BenefitId,
    CampaignRewardDeferredStatus Status, string Reason, CampaignRewardLoyaltyCalculation? Calculation,
    IReadOnlyList<string> ExecutionGates);
