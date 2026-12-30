namespace Tooba.Promotion.Domain.Policies;

// Numeric values are the existing Offer.Contracts SalesChannel wire values.
// 0 is authenticated Direct, not missing; null is unknown. Reject undefined
// values instead of accepting an arbitrary positive number.
internal static class CampaignEconomicSalesChannel
{
    internal static bool IsKnown(int? channel) => channel is >= 0 and <= 5;
}
