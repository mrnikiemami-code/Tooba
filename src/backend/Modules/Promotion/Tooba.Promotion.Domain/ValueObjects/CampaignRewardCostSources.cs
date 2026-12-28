namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Previously computed independent S13 diagnostics in the same request.
/// No new owner read, benefit selection, or gross estimate.</summary>
public sealed record CampaignRewardCostSources(
    IReadOnlyList<CampaignRewardGoodsProposal> Goods,
    IReadOnlyList<CampaignRewardTierProposal> Tiers,
    IReadOnlyList<CampaignRewardSetPriceProposal> SetPrices,
    IReadOnlyList<CampaignRewardEconomicBundleProposal> EconomicBundles,
    IReadOnlyList<CampaignRewardGiftProposal> Gifts,
    IReadOnlyList<CampaignRewardGiftChoiceProposal> Choices,
    IReadOnlyList<CampaignRewardShippingProposal> Shipping,
    IReadOnlyList<CampaignRewardCreditProposal> Credit,
    IReadOnlyList<CampaignRewardLoyaltyProposal> Loyalty);
