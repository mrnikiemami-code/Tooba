using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Cart.Contracts.Errors;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Read only real, already-authorized bundle purchase lines. Component references are
// used exclusively to resolve weight, never as independent purchase lines or prices.
internal sealed class CampaignBundlePurchaseFactReader(ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext storeCommerce, IOfferBundleLookup bundles,
    IBundlePriceLookupGateway prices, ICatalogCheckoutLookup catalog)
{
    internal CampaignRewardOwnerReadIndex OpenRewardOwnerRead(SalesChannel channel) => new(bundles.OpenRewardReadSession(channel));

    internal async Task<IReadOnlyList<EligibilityPurchase>> ReadAsync(
        IReadOnlyList<CartEligibilityBundleLine> lines, string market, string currency,
        SalesChannel channel, DateTimeOffset at, CancellationToken token, CampaignRewardOwnerReadIndex? ownerRead = null)
    {
        token.ThrowIfCancellationRequested();
        var context = EligibilityCommerceScope.Require(commerce);
        var store = storeCommerce.Current ?? throw new InvalidOperationException(EligibilityInvariantDiagnostics.BundleCommerceUnresolved);
        if (string.IsNullOrWhiteSpace(market)
            || !(store.AllowedMarkets is { } allowed ? allowed.Contains(market) : store.Market == market)
            || !IsCurrency(currency) || !Enum.IsDefined(channel)
            || !string.Equals(store.SalesChannel?.Trim(), channel.ToString(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.BundleCommerceScopeInvalid);
        if (lines.Any(x => !IsValidLine(x, currency))
            || lines.Select(x => x.LineId).Distinct().Count() != lines.Count)
            throw InvalidBundle();
        if (lines.Count == 0) return [];

        var output = new List<EligibilityPurchase>(lines.Count);
        // One target per immutable revision even when the owner supplied multiple
        // separate lines. Each chunk respects the existing owner limits.
        foreach (var batch in lines.GroupBy(x => x.Key).Chunk(60))
        {
            token.ThrowIfCancellationRequested();
            var keys = batch.Select(g => g.Key).ToArray();
            if (batch.Any(g => g.Select(l => l.SellerId).Distinct().Count() != 1)) throw InvalidBundle();
            var proofs = ownerRead?.BundleSession is { } session
                ? await session.ReadSaleProofsAsync(keys, currency, token)
                : await bundles.GetSaleProofBatchAsync(new(batch.Select(g =>
                    new BundleSaleProofTarget(g.Key, g.First().SellerId)).ToArray(), currency, channel), token);
            var definitions = proofs.ToDictionary(x => x.Key, x => x.Value.Definition);
            var targets = new List<BundlePriceTarget>(keys.Length);
            var quantities = new Dictionary<BundleRevisionKey, decimal>();
            foreach (var group in batch)
            {
                if (!definitions.TryGetValue(group.Key, out var definition)
                    || group.Any(x => !MatchesDefinition(x, definition)))
                    throw InvalidBundle();
                var first = group.First();
                targets.Add(new(group.Key, first.SellerId, first.CompositionFingerprint));
                try { quantities.Add(group.Key, group.Sum(x => x.Quantity)); }
                catch (OverflowException) { throw InvalidBundle(); }
            }
            foreach (var target in targets)
            {
                if (!proofs.TryGetValue(target.Key, out var proof)
                    || !MatchesReadiness(target, proof.Readiness, quantities[target.Key]))
                    // Do not drop an unavailable or unproved line: that could change negated conditions.
                    throw new SemanticException(new SemanticError(CartErrorCodes.OfferUnavailable));
            }

            IReadOnlyDictionary<BundleRevisionKey, BundleBasePriceQuote> quotes = new Dictionary<BundleRevisionKey, BundleBasePriceQuote>();
            try { quotes = await prices.ResolveBundlePricesBatchAsync(new(targets, market, channel, currency, at), token); }
            catch (ContractOperationException) { /* A missing price is Unknown, not a component sum. */ }
            catch (TimeoutException) { /* Non-price conditions remain evaluable. */ }
            var componentFacts = keys.SelectMany(key => proofs[key].Components).ToArray();
            var identities = componentFacts.Where(c => c.Identity is not null && c.Identity.OfferId == c.OfferId)
                .GroupBy(c => c.OfferId).Where(g => g.Select(c => c.Identity).Distinct().Count() == 1)
                .ToDictionary(g => g.Key, g => g.First().Identity!);
            var grams = ownerRead is null ? await ReadWeightFactsAsync(identities, token)
                : await ownerRead.ReadWeightsAsync(catalog, identities.Values.Select(x => x.CatalogVariantId).Distinct().ToArray(), token);
            foreach (var group in batch)
            {
                var definition = definitions[group.Key];
                var weight = ResolveUnitGrams(definition, channel, identities, grams);
                var quote = quotes.GetValueOrDefault(group.Key);
                var components = BuildRewardComponents(definition, proofs[group.Key]);
                foreach (var line in group)
                {
                    var purchase = BuildLine(line, quote, weight, market, currency, channel, at);
                    var price = purchase.PriceId is not null && quote is not null
                        ? new CampaignRewardPriceFact(quote.PriceId, "BundleBase", null, quote.ValidFrom,
                            quote.ValidTo, quote.Currency, quote.CurrencyScale, null, true) : null;
                    output.Add(purchase with { RewardFacts = new(line.LineId, null, null, components, price) });
                }
            }
        }
        if (!ReferenceEquals(context, commerce.Current) || !ReferenceEquals(store, storeCommerce.Current))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.BundleCommerceChanged);
        return output.OrderBy(x => x.LineId).ToArray();
    }

    // Sidecar retains original component demand, never expands units or creates paid component lines.
    private static IReadOnlyList<CampaignRewardComponentFact>? BuildRewardComponents(
        BundleDefinitionReference definition, BundleSaleProof proof)
    {
        if (proof.Components.Count != definition.Components.Count
            || proof.Components.Select(c => c.OfferId).Distinct().Count() != proof.Components.Count) return null;
        var byOffer = proof.Components.ToDictionary(c => c.OfferId);
        var result = new List<CampaignRewardComponentFact>(definition.Components.Count);
        foreach (var component in definition.Components)
        {
            if (!byOffer.TryGetValue(component.OfferId, out var fact)) return null;
            var identity = fact.Identity;
            var capability = fact.Capability;
            var owner = identity is not null && identity.OfferId == component.OfferId
                && identity.SellerPartyId == component.SellerPartyId && identity.CatalogVariantId != Guid.Empty
                && capability is not null && capability.OfferId == component.OfferId && capability.Exists
                ? new CampaignRewardOfferFact(component.OfferId, identity.CatalogVariantId, identity.SellerPartyId,
                    capability.SaleCapable, capability.GiftCapable && capability.EligibleForGift, fact.AvailableQuantity)
                : null;
            result.Add(new(component.OfferId, component.Quantity, owner));
        }
        return result.AsReadOnly();
    }

    private async Task<IReadOnlyDictionary<Guid, long?>> ReadWeightFactsAsync(
        IReadOnlyDictionary<Guid, OfferReference> identities, CancellationToken token)
    {
        var grams = new Dictionary<Guid, long?>();
        foreach (var chunk in identities.Values.Select(x => x.CatalogVariantId).Distinct().Chunk(200))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var facts = await catalog.GetShippingWeightGramsByVariantIdsAsync(chunk, token);
                foreach (var id in chunk)
                    if (facts.TryGetValue(id, out var value)) grams.Add(id, value);
            }
            catch (ContractOperationException) { /* Weight is unproved. */ }
            catch (TimeoutException) { /* Keep unrelated variant facts. */ }
        }
        return grams;
    }

    internal static bool IsValidLine(CartEligibilityBundleLine? line, string currency) =>
        line is not null && line.LineId != Guid.Empty && line.Key is { BundleRevision: > 0 }
        && line.Key.BundleId != Guid.Empty && line.SellerId != Guid.Empty
        && line.Quantity > 0 && line.Quantity == decimal.Truncate(line.Quantity)
        && IsCurrency(currency) && line.Currency == currency && IsFingerprint(line.CompositionFingerprint);

    internal static bool MatchesDefinition(CartEligibilityBundleLine line, BundleDefinitionReference? definition) =>
        definition is not null && definition.BundleId == line.Key.BundleId
        && definition.BundleRevision == line.Key.BundleRevision && definition.SellerPartyId == line.SellerId
        && definition.Currency == line.Currency && definition.IsPublishable && definition.GateCode is null
        && definition.CompositionMode == BundleCompositionMode.FixedAllOf
        && IsFingerprint(definition.CompositionFingerprint) && definition.CompositionFingerprint == line.CompositionFingerprint
        && definition.Components is { Count: > 0 } && definition.Components.All(x => x is not null
            && x.OfferId != Guid.Empty && x.SellerPartyId == line.SellerId && x.Quantity > 0)
        && definition.Components.Select(x => x.OfferId).Distinct().Count() == definition.Components.Count;

    internal static bool MatchesReadiness(BundlePriceTarget target, BundleSaleReadinessFact? readiness, decimal units) =>
        readiness is not null && readiness.Key == target.Key && readiness.SaleCapable && readiness.Available
        && readiness.CompositionFingerprint == target.CompositionFingerprint && units > 0
        && units == decimal.Truncate(units) && readiness.MaximumCompleteBundleUnits >= units
        && readiness.MaximumCompleteBundleUnits == decimal.Truncate(readiness.MaximumCompleteBundleUnits);

    internal static decimal? ResolveUnitGrams(BundleDefinitionReference definition, SalesChannel channel,
        IReadOnlyDictionary<Guid, OfferReference> identities, IReadOnlyDictionary<Guid, long?> grams)
    {
        if (definition.Components is not { Count: > 0 }) return null;
        decimal total = 0;
        try
        {
            foreach (var component in definition.Components)
            {
                if (!identities.TryGetValue(component.OfferId, out var offer) || offer is null
                    || offer.OfferId != component.OfferId || offer.SellerPartyId != definition.SellerPartyId
                    || offer.Channel != channel || offer.Status != OfferStatus.Active
                    || offer.CatalogVariantId == Guid.Empty || component.Quantity <= 0
                    || !grams.TryGetValue(offer.CatalogVariantId, out var weight) || weight is not > 0)
                    return null;
                total += component.Quantity * weight.Value;
            }
        }
        catch (OverflowException) { return null; }
        return total > 0 ? total : null;
    }

    internal static EligibilityPurchase BuildLine(CartEligibilityBundleLine line, BundleBasePriceQuote? quote,
        decimal? weight, string market, string currency, SalesChannel channel, DateTimeOffset at)
    {
        // Price is independent of component prices, from the exact authored bundle quote.
        var valid = quote is not null && quote.PriceId != Guid.Empty && quote.Key == line.Key
            && quote.SellerPartyId == line.SellerId && quote.CompositionFingerprint == line.CompositionFingerprint
            && quote.Market == market && quote.Channel == channel && quote.Currency == currency
            && quote.CurrencyScale is >= 0 and <= 4 && quote.Amount is >= 0 and < 1000000000000000m
            && decimal.Round(quote.Amount, quote.CurrencyScale) == quote.Amount && quote.RetiredAt is null
            && quote.ValidFrom <= at && (quote.ValidTo is null || at < quote.ValidTo);
        decimal? unit = valid ? quote!.Amount : null;
        decimal? total = null;
        try { total = unit * line.Quantity; }
        catch (OverflowException) { /* No fabricated subtotal. */ }
        return EligibilityPurchase.ForBundle(line.LineId, line.SellerId,
            new ScopedBundleKey(line.Key.BundleId, line.Key.BundleRevision), line.Quantity, unit, total,
            weight is > 0 ? weight : null, valid ? quote!.PriceId : null, line.CompositionFingerprint,
            valid ? quote!.CurrencyScale : null);
    }

    private static bool IsCurrency(string? value) => value is { Length: 3 } && value.All(c => c is >= 'A' and <= 'Z');
    private static bool IsFingerprint(string? value) => value is { Length: 64 }
        && value.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
    private static SemanticException InvalidBundle() => new(new SemanticError(CartErrorCodes.Rejected));
}
