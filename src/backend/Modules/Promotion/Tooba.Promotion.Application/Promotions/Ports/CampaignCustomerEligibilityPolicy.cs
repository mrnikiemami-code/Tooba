using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>
/// Bounded runtime customer-targeting for promotion eligibility. The owner-side campaign tree is
/// expanded only against the single buyer's own level/group facts; no population is ever enumerated.
/// </summary>
public interface ICampaignCustomerEligibilityPolicy
{
    /// <summary>The campaign whose typed targeting governs the given promotion, or null when unconstrained.</summary>
    Guid? CampaignFor(Guid promotionId);

    /// <summary>
    /// True only when the buyer satisfies the include side and matches no exclude leaf. A targeting that
    /// cannot be proven (missing buyer identity, owner outage) throws a typed fault and never matches.
    /// </summary>
    Task<bool> MatchesAsync(Guid campaignId, PromotionEligibilityFacts facts, CancellationToken token);

    /// <summary>Independent targeting boundary. The caller must supply a trusted Customer User ID,
    /// not a Party ID; checkout identity mapping is deliberately outside this package.</summary>
    Task<bool> MatchesCustomerAsync(Guid campaignId, Guid customerUserId, PromotionEligibilityFacts facts, CancellationToken token);
}
