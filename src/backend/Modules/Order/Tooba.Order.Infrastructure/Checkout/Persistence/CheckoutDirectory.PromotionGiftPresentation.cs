using System.Globalization;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

public sealed partial class CheckoutDirectory
{
    // Pure presentation enrichment of exactly the choices already authorized by Promotion.
    // No Catalog/Offer label changes eligibility, funding, composition or price.
    private async Task<IReadOnlyList<StorefrontPromotionGiftPresentation>?> ReadPromotionGiftPresentationsAsync(
        PromotionQuoteOutcome outcome, CancellationToken token)
    {
        var items = (outcome.GiftChoices ?? []).SelectMany(c => c.Options)
            .Select(o => (o.Selection, OfferId: o.OfferId, o.BundleId, o.BundleRevision))
            .Concat((outcome.Proposal?.Gifts ?? []).Select(g =>
                (g.Selection, OfferId: (Guid?)g.ReferenceOfferId, g.BundleId, g.BundleRevision)))
            .Distinct().ToArray();
        if (items.Length == 0) return [];
        if (_giftPresentationCatalog is null) return null;
        var keys = items.Where(i => i.BundleId.HasValue && i.BundleRevision.HasValue)
            .Select(i => new BundleRevisionKey(i.BundleId!.Value, i.BundleRevision!.Value)).Distinct().ToArray();
        if (items.Any(i => i.BundleId.HasValue != i.BundleRevision.HasValue)
            || (keys.Length != 0 && _giftPresentationBundles is null)) return null;
        IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference> bundles = keys.Length == 0
            ? new Dictionary<BundleRevisionKey, BundleDefinitionReference>()
            : await _giftPresentationBundles!.FindBundlesBatchAsync(keys, token);
        var offerIds = items.Where(i => !i.BundleId.HasValue && i.OfferId.HasValue)
            .Select(i => i.OfferId!.Value)
            .Concat(bundles.Values.SelectMany(b => b.Components).Select(c => c.OfferId)).Distinct().ToArray();
        if (offerIds.Length == 0) return null;
        var offers = await _offers.FindOffersBatchAsync(offerIds, token);
        var titles = await _giftPresentationCatalog.GetVariantPresentationsAsync(
            offers.Values.Select(o => o.CatalogVariantId).Distinct().ToArray(), token);

        string? Title(Guid id) => offers.TryGetValue(id, out var offer)
            && offer.OfferId == id && titles.TryGetValue(offer.CatalogVariantId, out var title)
            && title.VariantId == offer.CatalogVariantId && !string.IsNullOrWhiteSpace(title.LocalizedTitle)
            ? title.LocalizedTitle : null;

        var result = new List<StorefrontPromotionGiftPresentation>(items.Length);
        foreach (var item in items)
        {
            string? title;
            if (item.BundleId is Guid bundleId && item.BundleRevision is long revision)
            {
                if (!bundles.TryGetValue(new(bundleId, revision), out var bundle)
                    || bundle.BundleId != bundleId || bundle.BundleRevision != revision
                    || !bundle.IsPublishable || bundle.CompositionMode != BundleCompositionMode.FixedAllOf
                    || bundle.CompositionFingerprint != item.Selection.CompositionFingerprint
                    || bundle.Components.Count == 0) return null;
                var parts = new List<string>();
                foreach (var component in bundle.Components)
                {
                    var componentTitle = Title(component.OfferId);
                    if (componentTitle is null || component.Quantity <= 0) return null;
                    parts.Add(componentTitle + (component.Quantity == 1 ? "" :
                        " × " + component.Quantity.ToString(CultureInfo.InvariantCulture)));
                }
                title = string.Join(" + ", parts);
            }
            else title = item.OfferId is Guid id ? Title(id) : null;
            if (string.IsNullOrWhiteSpace(title)) return null;
            result.Add(new(item.Selection, title));
        }
        return result;
    }
}
