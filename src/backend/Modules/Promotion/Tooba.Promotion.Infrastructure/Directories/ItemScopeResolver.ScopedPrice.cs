using Tooba.Offer.Contracts.Ports;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class ItemScopeResolver
{
    /// <summary>Read exact current eligible Offer price facts through existing bounded owner ports.
    /// Large or incomplete scopes are never represented by their first page.</summary>
    public async Task<PromotionScopedPriceProof> ReadScopedPriceOffersAsync(Guid? ownerSellerId,
        string? market, string currency, PromotionQualificationScope scope, CancellationToken token)
    {
        var ctx = Context(currency);
        if (market is null || market != ctx.Market || ownerSellerId == Guid.Empty) Invalid();
        if (currencies is null) return new(false, []);
        var allowed = (await currencies.ListActiveAsync(token)).Where(x => x.Code == ctx.Currency).ToArray();
        if (allowed.Length != 1 || allowed[0].DecimalPlaces is < 0 or > 4) return new(false, []);
        var scale = allowed[0].DecimalPlaces;
        var modes = (scope.Spec is null ? 0 : 1) + (scope.DirectBatches is null ? 0 : 1)
            + (scope.StoredSelector is null ? 0 : 1);
        var bundleKeys = scope.BundleRevisions ?? [];
        if (modes != 1 && !(modes == 0 && bundleKeys.Count > 0)
            || (scope.StoredSelector is null) != (scope.Probe is null)) Invalid();
        var bundleFacts = await ReadExactBundlePriceFactsAsync(ownerSellerId, ctx, scale, bundleKeys, token);
        if (bundleFacts is null) return new(false, []);
        if (modes == 0) return new(true, [], bundleFacts);

        var facts = new Dictionary<Guid, ScopedPriceOfferFact>();
        bool Add(Guid offerId, Guid sellerId, decimal? amount, string? code)
        {
            if (offerId == Guid.Empty || sellerId == Guid.Empty || ownerSellerId is { } owner && owner != sellerId
                || code != ctx.Currency || amount is not decimal authoritative
                || !CampaignScopedPriceMatrix.TryToMinor(authoritative, scale, out var minor)) throw StoredScopeMatcher.Invalid();
            var fact = new ScopedPriceOfferFact(offerId, sellerId, minor, ctx.Currency);
            if (facts.TryGetValue(offerId, out var prior) && prior != fact) Invalid();
            facts[offerId] = fact;
            return facts.Count + bundleFacts.Count <= CampaignScopedPriceMatrix.MaximumOffers;
        }

        Task<bool> Visit(IReadOnlyList<OfferItemScopeRow> rows, IReadOnlyDictionary<Guid, PriceItemScopeValue> eligible)
        {
            foreach (var row in rows)
            {
                if (!eligible.TryGetValue(row.OfferId, out var price) || price is null || price.OfferId != row.OfferId) Invalid();
                if (!Add(row.OfferId, row.SellerPartyId, price!.Amount, price.Currency)) return Task.FromResult(false);
            }
            return Task.FromResult(true);
        }

        bool finished;
        if (scope.DirectBatches is { } batches)
            finished = await VisitDirectEligibleRowsAsync(ownerSellerId, ctx, batches, Visit, token);
        else if (scope.StoredSelector is { } stored)
            finished = await VisitStoredDynamicAsync(ownerSellerId, ctx, stored, scope.Probe!,
                row => Add(row.OfferId, row.SellerId, row.SalePrice, row.SalePriceCurrency), token);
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
                if (!await Visit(priced.Where(x => variants.Contains(x.CatalogVariantId)).ToArray(), eligible))
                {
                    finished = false;
                    break;
                }
            }
        }
        else return new(false, []); // Persisted direct/dynamic must use their bounded canonical representations.

        return new(finished, finished ? facts.Values.OrderBy(x => x.OfferId).ToArray() : [], finished ? bundleFacts : []);
    }
}
