using Tooba.Offer.Contracts.Ports;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class ItemScopeResolver
{
    /// <inheritdoc />
    public async Task<int?> ReadQuantityPrecisionAsync(Guid? ownerSellerId, string? market,
        string currency, PromotionQualificationScope scope, CancellationToken token)
    {
        var ctx = Context(currency);
        if (market is null || market != ctx.Market || ownerSellerId == Guid.Empty) Invalid();
        var modes = (scope.Spec is null ? 0 : 1) + (scope.DirectBatches is null ? 0 : 1)
            + (scope.StoredSelector is null ? 0 : 1);
        var hasBundles = scope.BundleRevisions is { Count: > 0 };
        if (modes != 1 && !(modes == 0 && hasBundles)
            || (scope.StoredSelector is null) != (scope.Probe is null)) Invalid();
        // The owning matrix separately proves all exact bundle identities; a complete fixed pack is whole.
        if (modes == 0) return 0;

        int? maximum = hasBundles ? 0 : null;
        async Task<bool> ReadPage(IEnumerable<Guid> variantIds)
        {
            var ids = variantIds.Distinct().ToArray();
            if (ids.Length == 0) return true;
            var precision = await catalog.GetQuantityPrecisionAsync(ids, token);
            if (!precision.Authoritative || precision.MaxDecimalPlaces is not int places || places < 0)
                return false;
            maximum = Math.Max(maximum ?? 0, places);
            return true;
        }

        Task<bool> Visit(IReadOnlyList<OfferItemScopeRow> rows, IReadOnlyDictionary<Guid, PriceItemScopeValue> eligible) =>
            ReadPage(rows.Select(row => row.CatalogVariantId));

        bool finished;
        if (scope.DirectBatches is { } batches)
            finished = await VisitDirectEligibleRowsAsync(ownerSellerId, ctx, batches, Visit, token);
        else if (scope.StoredSelector is { } stored)
            finished = await VisitStoredDynamicAsync(ownerSellerId, ctx, stored, scope.Probe!, _ => true, token,
                rows => ReadPage(rows.Select(row => row.VariantId)));
        else if (scope.Spec is { Mode: "all", Direct: null, Dynamic: null })
        {
            finished = true;
            var filter = new OfferItemScopeFilter(SellerIds: ownerSellerId is { } owner ? [owner] : null,
                Channel: ctx.Channel);
            await foreach (var rows in ActiveOfferPagesAsync(filter, token))
            {
                var eligible = await prices.GetEligiblePricesAsync(rows.Select(x => x.OfferId).ToArray(),
                    BasePriceFilter(ctx), token);
                var priced = rows.Where(x => eligible.ContainsKey(x.OfferId)).ToArray();
                if (priced.Length == 0) continue;
                var variants = (await catalog.ResolveExistingVariantIdsAsync(priced.Select(x => x.CatalogVariantId)
                    .Distinct().ToArray(), token)).ToHashSet();
                if (!await ReadPage(priced.Where(x => variants.Contains(x.CatalogVariantId)).Select(x => x.CatalogVariantId)))
                {
                    finished = false;
                    break;
                }
            }
        }
        else return null;
        return finished ? maximum : null;
    }
}
