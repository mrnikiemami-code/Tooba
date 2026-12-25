using Tooba.Offer.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class ItemScopeResolver
{
    /// <summary>Reads only the exact bounded product identities already admitted by the owning contract.</summary>
    public async Task<IReadOnlyDictionary<Guid, string>> ReadQualificationProductNamesAsync(
        IReadOnlyCollection<Guid> productIds, string culture, CancellationToken token)
    {
        if (productIds.Count is < 1 or > PromotionProductQuantityOperands.MaximumProducts
            || productIds.Any(id => id == Guid.Empty) || productIds.Distinct().Count() != productIds.Count
            || string.IsNullOrWhiteSpace(culture)) Invalid();
        var names = await catalog.GetProductNamesAsync(productIds, culture, token);
        return names.Where(pair => productIds.Contains(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
    }

    /// <summary>Proves the full distinct product population or returns incomplete; stops on overflow.</summary>
    public async Task<PromotionQualificationProducts> ReadQualificationProductsAsync(Guid? ownerSellerId,
        string? market, string currency, PromotionQualificationScope scope, CancellationToken token)
    {
        var ctx = Context(currency);
        if (market is null || market != ctx.Market) Invalid();
        var modes = (scope.Spec is null ? 0 : 1) + (scope.DirectBatches is null ? 0 : 1)
            + (scope.StoredSelector is null ? 0 : 1);
        if (modes != 1 || (scope.StoredSelector is null) != (scope.Probe is null)) Invalid();

        if (scope.Spec is { } spec)
        {
            // Use the existing owner summary contract. It already has an exact distinct total and
            // bounded product rows; never substitute a browser page or an incomplete count.
            var result = await ResolveAsync(new(ownerSellerId, ctx.Currency, "fa-IR", spec), token);
            var ids = result.Products.Select(x => x.ProductId).ToArray();
            var complete = result.Status == "valid" && result.IssueCodes.Count == 0
                && result.ProductCount <= PromotionProductQuantityOperands.MaximumProducts
                && result.ProductCount == ids.Length && ids.All(id => id != Guid.Empty)
                && ids.Distinct().Count() == ids.Length;
            return new(complete, complete ? ids : []);
        }

        var products = new HashSet<Guid>();
        bool Add(Guid productId)
        {
            if (productId == Guid.Empty) Invalid();
            products.Add(productId);
            return products.Count <= PromotionProductQuantityOperands.MaximumProducts;
        }

        bool finished;
        if (scope.DirectBatches is { } batches)
        {
            finished = await VisitDirectEligibleRowsAsync(ownerSellerId, ctx, batches, (rows, _) => ReadPageAsync(rows), token);
        }
        else
        {
            finished = await VisitStoredDynamicAsync(ownerSellerId, ctx, scope.StoredSelector!, scope.Probe!,
                candidate => Add(candidate.ProductId), token);
        }
        return new(finished, finished ? products.OrderBy(x => x).ToArray() : []);

        async Task<bool> ReadPageAsync(IReadOnlyList<OfferItemScopeRow> rows)
        {
            if (rows.Count == 0) return true;
            var variants = rows.Select(x => x.CatalogVariantId).Distinct().ToArray();
            var facts = (await catalog.GetVariantFactsAsync(variants, "fa-IR", token)).ToArray();
            if (facts.Length != variants.Length || !facts.Select(x => x.VariantId).ToHashSet().SetEquals(variants))
                Invalid();
            foreach (var fact in facts)
                if (!Add(fact.ProductId)) return false;
            return true;
        }
    }
}
