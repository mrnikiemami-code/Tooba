using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>
/// Builds the typed-membership eligibility policy for one evaluation scope, or null when no candidate
/// campaign authored typed criteria (eligibility behavior unchanged). The owner decides the audience
/// market; request input never selects references directly.
/// </summary>
public interface ICampaignCustomerEligibilityFactory
{
    Task<ICampaignCustomerEligibilityPolicy?> CreateAsync(IReadOnlyList<PromotionDefinition> candidates,
        string? requestMarket, Guid? requestSeller, CancellationToken token);
}
