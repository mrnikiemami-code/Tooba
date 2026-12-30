namespace Tooba.Promotion.Domain.ValueObjects;

// Common read-only identity/window for economic proof validation. Unlike a
// CampaignPlanHeader this has no Checkout/OrderIntent or acceptance authority.
internal sealed record CampaignEconomicReadWindow(CampaignPolicyScope Scope, Guid CartId, int CartVersion,
    CampaignPolicyIdentity Policy, long Generation, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil)
{
    internal static CampaignEconomicReadWindow FromAccepted(CampaignPlanHeader h) =>
        new(h.Scope, h.CartId, h.CartVersion, h.Policy, h.Generation, h.AcceptedFrom, h.AcceptedUntil);
}
