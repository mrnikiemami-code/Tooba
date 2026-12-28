using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.Catalog.Contracts.Ports;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Adapters;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Only ordinary paid Offer lines from an authorized server-side cart/order snapshot.
// Gifts and bundle components are NOT purchase lines. This is not an HTTP DTO.
internal sealed record AuthorizedOfferPurchase(Guid LineId, Guid OfferId, Guid SellerId,
    Guid VariantId, decimal Quantity, string Currency, Guid? MerchandisingCampaignId = null);

internal sealed record ResolvedOfferPurchases(string Market, string Currency, SalesChannel Channel,
    DateTimeOffset At, IReadOnlyList<EligibilityPurchase> Lines);

internal sealed class CampaignPurchaseFactReader(
    ICurrentCommerceContext commerce, ICurrentStoreCommerceContext storeCommerce,
    IClock clock, IOfferLookupGateway offers, IOfferGiftEligibilityLookup capabilities,
    ICatalogPromotionPurchaseFacts catalog, ICatalogCheckoutLookup checkout,
    IQuantityNormalizer normalizer, IPriceLookupGateway pricing, CampaignCartPriceAuthority merchandising)
{
    // Market and line currency come from the already-authorized basket, not the default currency.
    // A mixed-currency cart must be partitioned by its owner; silently dropping lines is forbidden.
    internal Task<ResolvedOfferPurchases> ReadAsync(IReadOnlyList<AuthorizedOfferPurchase> lines,
        string market, string currency, CancellationToken token, DateTimeOffset? evaluatedAt = null,
        CampaignRewardOwnerReadIndex? ownerRead = null) =>
        ReadCoreAsync(lines, market, currency, token, evaluatedAt, null, ownerRead);

    internal async Task<ResolvedOfferPurchases> ReadCardsAsync(IReadOnlyList<Guid> offerIds,
        CancellationToken token, DateTimeOffset evaluatedAt)
    {
        var context = EligibilityCommerceScope.Require(commerce);
        var store = storeCommerce.Current ?? throw new InvalidOperationException(EligibilityInvariantDiagnostics.PurchaseCommerceUnresolved);
        if (offerIds.Count is < 1 or > 40 || offerIds.Contains(Guid.Empty)
            || offerIds.Distinct().Count() != offerIds.Count)
            throw new ArgumentException("Invalid card batch.", nameof(offerIds));
        // This is the display currency of a storefront context, never a cart-line currency.
        var market = store.Market ?? throw new InvalidOperationException(EligibilityInvariantDiagnostics.PurchaseMarketUnresolved);
        var currency = store.DefaultCurrency ?? throw new InvalidOperationException(EligibilityInvariantDiagnostics.PurchaseCurrencyUnresolved);
        var identities = await offers.FindOffersBatchAsync(offerIds, token);
        var candidates = offerIds.Where(id => identities.TryGetValue(id, out var identity)
                && identity.OfferId == id && identity.SellerPartyId != Guid.Empty && identity.CatalogVariantId != Guid.Empty)
            .Select(id => new AuthorizedOfferPurchase(id, id, identities[id].SellerPartyId,
                identities[id].CatalogVariantId, 0, currency)).ToArray();
        var resolved = await ReadCoreAsync(candidates, market, currency, token, evaluatedAt, identities);
        if (!ReferenceEquals(context, commerce.Current) || !ReferenceEquals(store, storeCommerce.Current))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.PurchaseCommerceChangedCardReads);
        return resolved;
    }

    private async Task<ResolvedOfferPurchases> ReadCoreAsync(IReadOnlyList<AuthorizedOfferPurchase> lines,
        string market, string currency, CancellationToken token, DateTimeOffset? evaluatedAt,
        IReadOnlyDictionary<Guid, OfferReference>? cardIdentities, CampaignRewardOwnerReadIndex? ownerRead = null)
    {
        token.ThrowIfCancellationRequested();
        var context = EligibilityCommerceScope.Require(commerce);
        var store = storeCommerce.Current ?? throw new InvalidOperationException(EligibilityInvariantDiagnostics.PurchaseCommerceUnresolved);
        if (string.IsNullOrWhiteSpace(market)
            || !(store.AllowedMarkets is { } allowed ? allowed.Contains(market) : store.Market == market)
            || currency is not { Length: 3 } || currency.Any(c => c is < 'A' or > 'Z')
            || !Enum.TryParse<SalesChannel>(store.SalesChannel, true, out var channel)
            || !Enum.IsDefined(channel)
            || !string.Equals(channel.ToString(), store.SalesChannel?.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.PurchaseCommerceScopeInvalid);
        lines = lines.ToArray();
        if (lines.Any(x => x.LineId == Guid.Empty || x.OfferId == Guid.Empty || x.SellerId == Guid.Empty
                || x.VariantId == Guid.Empty || (cardIdentities is null ? x.Quantity <= 0 : x.Quantity != 0) || x.Currency != currency
                || x.MerchandisingCampaignId == Guid.Empty)
            || lines.Select(x => x.LineId).Distinct().Count() != lines.Count)
            throw new ArgumentException("Invalid authorized purchase lines.", nameof(lines));

        var now = evaluatedAt ?? clock.UtcNow;
        if (lines.Count == 0) return new(market, currency, channel, now, []);
        var result = new List<EligibilityPurchase>(lines.Count);
        // Fixed-size chunks; only distinct requested references, no per-line foreign queries.
        foreach (var chunk in lines.Chunk(2000))
        {
            var ids = chunk.Select(x => x.OfferId).Distinct().ToArray();
            var combined = cardIdentities is not null ? null : ownerRead?.BundleSession is { } session
                ? await session.ReadOfferFactsAsync(ids, token) : await capabilities.GetOfferFactsBatchAsync(ids, token);
            // Null only denotes an older implementation (including existing unit doubles).
            // Production owner returns an empty/nonempty map, never a second identity/capability read.
            var identities = cardIdentities ?? (combined is null ? await offers.FindOffersBatchAsync(ids, token)
                : combined.ToDictionary(p => p.Key, p => p.Value.Identity));
            var sale = combined is null ? await capabilities.GetOfferGiftEligibilityBatchAsync(ids, token)
                : combined.ToDictionary(p => p.Key, p => p.Value.Capability);
            var valid = chunk.Where(line => identities.TryGetValue(line.OfferId, out var identity)
                && sale.TryGetValue(line.OfferId, out var capability)
                && HasSaleIdentity(line, identity, capability, channel, cardIdentities is not null)).ToArray();
            if (cardIdentities is null && valid.Length != chunk.Length)
                throw new InvalidOperationException(EligibilityInvariantDiagnostics.PurchaseOfferIdentityInvalid);
            if (valid.Length == 0) continue;

            var variants = valid.Select(x => identities[x.OfferId].CatalogVariantId).Distinct().ToArray();
            var products = await catalog.ReadAsync(variants, token);
            var policies = cardIdentities is not null ? null : ownerRead is null
                ? await checkout.GetEffectiveQuantityPoliciesForVariantIdsAsync(variants, token)
                : await ownerRead.ReadQuantitiesAsync(checkout, variants, token);
            var weights = cardIdentities is not null ? null : ownerRead is null
                ? await checkout.GetShippingWeightGramsByVariantIdsAsync(variants, token)
                : await ownerRead.ReadWeightsAsync(checkout, variants, token);
            var priceIds = valid.Where(x => x.MerchandisingCampaignId is null).Select(x => x.OfferId).Distinct().ToArray();
            var prices = priceIds.Length == 0 ? new Dictionary<Guid, PriceQuote>()
                : await pricing.ResolvePricesBatchAsync(priceIds, market, channel, currency, now, token);

            var campaignKeys = valid.Where(x => x.MerchandisingCampaignId.HasValue)
                .Select(x => new MerchandisingPriceKey(x.MerchandisingCampaignId!.Value, x.OfferId))
                .Distinct().ToArray();
            var campaignPrices = await merchandising.ResolveEligibleBatchAsync(campaignKeys, identities,
                market, channel, currency, now, token);
            foreach (var line in valid)
            {
                var identity = identities[line.OfferId];
                if (!products.TryGetValue(identity.CatalogVariantId, out var product)
                    || product.VariantId != identity.CatalogVariantId || product.ProductId == Guid.Empty)
                {
                    if (cardIdentities is not null) continue;
                    throw new InvalidOperationException(EligibilityInvariantDiagnostics.PurchaseCatalogIdentityInvalid);
                }
                if (cardIdentities is null && (!policies!.TryGetValue(identity.CatalogVariantId, out var policy)
                    || policy.ProductId != product.ProductId || policy.UnitOfMeasureId == Guid.Empty
                    || normalizer.Normalize(line.Quantity, policy) != line.Quantity))
                    throw new InvalidOperationException(EligibilityInvariantDiagnostics.PurchaseEffectiveQuantityInvalid);
                var quote = line.MerchandisingCampaignId is Guid campaignId
                    ? campaignPrices.GetValueOrDefault(new MerchandisingPriceKey(campaignId, line.OfferId))
                    : prices.GetValueOrDefault(line.OfferId);
                var purchase = BuildLine(line, identity, product, quote,
                    weights?.GetValueOrDefault(identity.CatalogVariantId), market, currency, channel,
                    quote is not null ? line.MerchandisingCampaignId : null);
                if (policies is not null && policies.TryGetValue(identity.CatalogVariantId, out var effective))
                {
                    var capability = sale[line.OfferId];
                    purchase = purchase with { RewardFacts = new(line.LineId,
                        new(effective.UnitOfMeasureId, effective.DecimalPlaces, effective.Step, effective.RoundingMode),
                        new(identity.OfferId, identity.CatalogVariantId, identity.SellerPartyId,
                            capability.SaleCapable, capability.GiftCapable && capability.EligibleForGift, null), null,
                        RewardPrice(line, purchase, quote, now)) };
                }
                result.Add(purchase);
            }
        }
        if (!ReferenceEquals(context, commerce.Current) || !ReferenceEquals(store, storeCommerce.Current))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.PurchaseCommerceChangedPurchaseFacts);
        return new(market, currency, channel, now, result.ToArray());
    }

    // Existing effective quote, no second owner read. Missing metadata affects S13 only.
    private static CampaignRewardPriceFact? RewardPrice(AuthorizedOfferPurchase line, EligibilityPurchase purchase,
        PriceQuote? quote, DateTimeOffset at)
    {
        if (quote?.Provenance is not { } proof || purchase.PriceId != quote.PriceId
            || string.IsNullOrWhiteSpace(proof.Revision) || proof.ValidFrom > at
            || proof.ValidTo is { } end && at >= end || proof.MerchandisingCampaignId != line.MerchandisingCampaignId
            || proof.QualifierKind != (line.MerchandisingCampaignId.HasValue ? "MerchandisingCampaign" : "Base"))
            return null;
        // The legacy Offer row has no historical currency scale. S13 validates the exact
        // major amount against the current authoritative registry + frozen campaign scale.
        return new(quote.PriceId, proof.QualifierKind, proof.Revision, proof.ValidFrom, proof.ValidTo,
            quote.Currency, null, proof.MerchandisingCampaignId, false);
    }

    internal static bool HasSaleIdentity(AuthorizedOfferPurchase line, OfferReference identity,
        OfferGiftEligibilityFact capability, SalesChannel channel, bool card = false) =>
        identity.OfferId == line.OfferId && identity.SellerPartyId == line.SellerId
        && identity.CatalogVariantId == line.VariantId && identity.Channel == channel
        && identity.Status == OfferStatus.Active && capability.OfferId == line.OfferId
        && capability.Exists && capability.SaleCapable
        && (card || ((identity.MinimumOrderQuantity is null || line.Quantity >= identity.MinimumOrderQuantity.Value)
        && (identity.MaximumOrderQuantity is null || line.Quantity <= identity.MaximumOrderQuantity.Value)));

    internal static EligibilityPurchase BuildLine(AuthorizedOfferPurchase line, OfferReference identity,
        CatalogPromotionPurchaseFact product, PriceQuote? quote, long? grams, string market, string currency,
        SalesChannel channel, Guid? quotedCampaignId = null)
    {
        // A base quote must never substitute for a missing or ineligible campaign quote.
        decimal? unit = line.MerchandisingCampaignId == quotedCampaignId && quote is not null
            && quote.PriceId != Guid.Empty && quote.OfferId == identity.OfferId
            && quote.Market == market && quote.Currency == currency && quote.Channel == channel
            && quote.IsAuthored && quote.TaxExclusive && quote.Amount >= 0 ? quote.Amount : null;
        decimal? subtotal = null;
        try { if (line.Quantity > 0) subtotal = unit * line.Quantity; }
        catch (OverflowException) { /* Amount remains unknown, never a zero or wrapped total. */ }
        return new(line.LineId, identity.OfferId, identity.SellerPartyId, identity.CatalogVariantId,
            product.ProductId, line.Quantity, unit, subtotal, grams is > 0 ? (decimal?)grams : null,
            product.BrandId, product.Categories, product.CategoriesWithAncestors,
            PriceId: unit.HasValue ? quote!.PriceId : null,
            MerchandisingCampaignId: unit.HasValue ? line.MerchandisingCampaignId : null);
    }
}
