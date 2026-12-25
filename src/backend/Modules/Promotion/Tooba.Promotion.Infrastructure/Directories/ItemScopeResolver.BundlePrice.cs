using Tooba.Offer.Contracts.Dtos;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class ItemScopeResolver
{
    /// <inheritdoc />
    public async Task<PromotionBundlePriceReadResult> ReadBundlePricesAsync(PromotionBundlePriceReadRequest request, CancellationToken token)
    {
        var ctx = Context(request.Currency);
        var operands = new PromotionBundleRevisionOperands(request.BundleRevisions ?? []);
        operands.RequireValid();
        var proof = await ReadScopedPriceOffersAsync(request.OwnerSellerId, ctx.Market, ctx.Currency,
            new(null, null, null, null, operands.Keys), token);
        if (!proof.Complete || proof.Offers.Count != 0 || proof.Bundles is null
            || proof.Bundles.Count != operands.Keys.Count
            || !proof.Bundles.Select(b => b.Key).ToHashSet().SetEquals(operands.Keys))
            return new(false, []);
        return new(true, proof.Bundles.Select(b => new PromotionBundlePriceReadRow(
            b.Key.BundleId, b.Key.BundleRevision, b.SellerId, b.BasePriceMinor, b.Currency)).ToArray());
    }

    private async Task<IReadOnlyList<ScopedPriceBundleFact>?> ReadExactBundlePriceFactsAsync(
        Guid? ownerSellerId, ScopeContext ctx, int scale, IReadOnlyList<ScopedBundleKey> keys, CancellationToken token)
    {
        if (keys.Count == 0) return [];
        if (keys.Count > CampaignScopedPriceMatrix.MaximumOffers
            || keys.Any(x => x is null || x.BundleId == Guid.Empty || x.BundleRevision < 1)
            || keys.Distinct().Count() != keys.Count || bundleLookup is null || bundlePrices is null
            // Unlike legacy Offer reads, a bundle must have an explicit trusted sales channel.
            || storeContext.Current?.SalesChannel is not { Length: > 0 } trustedChannel
            || !Enum.TryParse<SalesChannel>(trustedChannel, true, out var channel)
            || !Enum.IsDefined(channel) || !string.Equals(trustedChannel, channel.ToString(), StringComparison.OrdinalIgnoreCase))
            return null;

        var wanted = keys.Select(x => new BundleRevisionKey(x.BundleId, x.BundleRevision)).ToArray();
        var definitions = await bundleLookup.FindBundlesBatchAsync(wanted, token);
        if (definitions.Count != wanted.Length) return null;
        var targets = new List<BundlePriceTarget>(wanted.Length);
        foreach (var key in wanted)
        {
            if (!definitions.TryGetValue(key, out var definition) || definition is null
                || definition.BundleId != key.BundleId || definition.BundleRevision != key.BundleRevision
                || definition.CompositionMode != BundleCompositionMode.FixedAllOf || !definition.IsPublishable
                || definition.SellerPartyId == Guid.Empty || ownerSellerId is { } owner && owner != definition.SellerPartyId
                || definition.Currency != ctx.Currency || !IsBundleFingerprint(definition.CompositionFingerprint))
                return null;
            targets.Add(new(key, definition.SellerPartyId, definition.CompositionFingerprint));
        }

        var ready = new Dictionary<BundleRevisionKey, BundleSaleReadinessFact>();
        foreach (var group in targets.GroupBy(x => x.SellerPartyId))
        {
            var groupKeys = group.Select(x => x.Key).ToArray();
            var batch = await bundleLookup.GetSaleReadinessBatchAsync(
                new(groupKeys, group.Key, ctx.Currency, channel), token);
            if (batch.Count != groupKeys.Length) return null;
            foreach (var key in groupKeys)
                if (!batch.TryGetValue(key, out var fact) || fact is null || !ready.TryAdd(key, fact)) return null;
        }

        var request = new BundlePriceResolution(targets, ctx.Market, channel, ctx.Currency, ctx.Now);
        var quotes = await bundlePrices.ResolveBundlePricesBatchAsync(request, token);
        if (quotes.Count != wanted.Length) return null;
        var facts = new List<ScopedPriceBundleFact>(wanted.Length);
        foreach (var target in targets)
        {
            if (!quotes.TryGetValue(target.Key, out var quote)
                || !TryBundlePriceFact(target, ready[target.Key], quote, request, scale, out var fact)) return null;
            facts.Add(fact!);
        }
        return facts.OrderBy(x => x.Key.BundleId).ThenBy(x => x.Key.BundleRevision).ToArray();
    }

    // Verify the complete cross-owner join before converting amount. No fallback to a component or gift Offer.
    internal static bool TryBundlePriceFact(BundlePriceTarget target, BundleSaleReadinessFact readiness,
        BundleBasePriceQuote? quote, BundlePriceResolution request, int scale, out ScopedPriceBundleFact? fact)
    {
        fact = null;
        if (readiness.Key != target.Key || !readiness.SaleCapable || !readiness.Available
            || readiness.MaximumCompleteBundleUnits < 1
            || readiness.MaximumCompleteBundleUnits != decimal.Truncate(readiness.MaximumCompleteBundleUnits)
            || readiness.CompositionFingerprint != target.CompositionFingerprint
            || quote is null || quote.Key != target.Key || quote.PriceId == Guid.Empty
            || quote.SellerPartyId != target.SellerPartyId || quote.CompositionFingerprint != target.CompositionFingerprint
            || quote.Market != request.Market || quote.Channel != request.Channel || quote.Currency != request.Currency
            || quote.CurrencyScale != scale || quote.RetiredAt is not null || quote.ValidFrom > request.At
            || quote.ValidTo is { } end && end <= request.At
            || !CampaignScopedPriceMatrix.TryToMinor(quote.Amount, scale, out var minor)
            || minor is <= 0 or > CampaignScopedPriceMatrix.MaximumSafeMinor)
            return false;
        fact = new(new(target.Key.BundleId, target.Key.BundleRevision), target.SellerPartyId,
            minor, request.Currency, quote.PriceId, target.CompositionFingerprint);
        return true;
    }

    private static bool IsBundleFingerprint(string? value) => value is { Length: 64 }
        && value.All(ch => ch is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
}
