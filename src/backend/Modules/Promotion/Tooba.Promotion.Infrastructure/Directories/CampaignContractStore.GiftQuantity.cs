using Tooba.BuildingBlocks;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    private async Task RequireGiftQuantityPoliciesAsync(CampaignContractDocument document,
        IReadOnlyDictionary<Guid, OfferReference> references, CancellationToken token)
    {
        var policies = new Dictionary<Guid, EffectiveQuantityPolicy?>();
        foreach (var gift in document.Benefits.SelectMany(b => b.GiftItems.Concat(b.Tiers.SelectMany(t => t.Gifts))))
        {
            if (gift.RowKind == "bundle") continue; // Complete packages were validated as whole quantities.
            if (gift.OfferId is not { } id || !references.TryGetValue(id, out var offer)) throw ScopeRejected();
            if (!policies.TryGetValue(offer.CatalogVariantId, out var policy))
            {
                policy = giftQuantityPolicies is null ? null
                    : await giftQuantityPolicies.GetEffectiveQuantityPolicyForVariantAsync(offer.CatalogVariantId, token);
                policies.Add(offer.CatalogVariantId, policy);
            }
            // Unknown does not prove zero decimals even for a whole-unit input.
            if (policy is null || policy.ProductId == Guid.Empty || policy.UnitOfMeasureId == Guid.Empty)
                throw ScopeRejected();
            if (!CampaignQuantity.IsExact(gift.Quantity, policy.DecimalPlaces)
                || (policy.Step is { } step && (step <= 0 || gift.Quantity % step != 0)))
                throw ScopeRejected();
        }
    }
}
