using System.Security.Cryptography;
using System.Text;
using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts;
using Tooba.Catalog.Contracts.Ports;
using Tooba.Offer.Contracts.Ports;
using Tooba.Party.Contracts.Ports;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using System.Globalization;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Single server-side item-scope resolver: counts, matched rows, candidates and seller derivation.</summary>
internal sealed partial class ItemScopeResolver(
    ICurrentStoreCommerceContext storeContext,
    IClock clock,
    ICatalogItemScopeQuery catalog,
    IOfferItemScopeQueryGateway offers,
    IPriceItemScopeQueryGateway prices,
    IPartyLookup parties,
    ICatalogOfferReadGateway offerRead,
    IPromotionItemScopeSelectionStore selections, ICurrencyReferenceReader? currencies = null,
    IOfferBundleLookup? bundleLookup = null, IBundlePriceLookupGateway? bundlePrices = null) : IPromotionItemScopeResolver
{
    private const int MatchedPageSize = 20;
    private const int SellerListTake = 20;
    private const int RosterPageSize = 8;
    private const int RosterSearchTake = 2000;
    // The existing memory-backed initial dynamic read/paging contract must never
    // report a partial scope. Persisted recipients use the separate streaming matcher.
    private const int InitialDynamicMatchedLimit = 2000;

    private sealed record ScopeContext(string Market, string Channel, string Currency, DateTimeOffset Now);

    private ScopeContext Context(string currency)
    {
        var market = storeContext.Current?.Market?.Trim();
        if (string.IsNullOrEmpty(market) || market.Length > 16)
            throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionMarketUnavailable);
        var code = currency?.Trim().ToUpperInvariant() ?? "";
        if (code.Length != 3 || !code.All(c => c is >= 'A' and <= 'Z')) Invalid();
        var channel = storeContext.Current?.SalesChannel?.Trim();
        if (string.IsNullOrWhiteSpace(channel)) channel = "Marketplace";
        return new ScopeContext(market, channel, code, clock.UtcNow);
    }

    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionInvalid);

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string NormTerms(IEnumerable<string>? terms) =>
        string.Join('|', (terms ?? []).Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0).Take(5));

    private static PriceItemScopeFilter BasePriceFilter(ScopeContext ctx) => new(ctx.Market, ctx.Channel, ctx.Currency, ctx.Now);

    private static OfferItemScopeFilter SeedOfferFilter(Guid? ownerSellerId, ScopeContext ctx, IReadOnlyCollection<Guid> priceEligibleOfferIds) =>
        new(SellerIds: ownerSellerId is { } seller ? [seller] : null,
            OfferIds: priceEligibleOfferIds,
            Channel: ctx.Channel);

    private async Task<OfferItemScopeFilter> RestrictToCatalogVariantsAsync(OfferItemScopeFilter filter, CancellationToken token)
    {
        if (filter.VariantIds is not null) return filter;
        var variants = await offers.ListDistinctVariantIdsAsync(filter, token);
        if (variants.Count == 0) return filter with { VariantIds = Array.Empty<Guid>() };
        var existing = await catalog.ResolveExistingVariantIdsAsync(variants, token);
        return filter with { VariantIds = existing };
    }

    private async Task<(Guid[] Variants, Guid[] Sellers)> SearchIdsAsync(IReadOnlyList<string> terms, CancellationToken token)
    {
        var clean = terms.Select(t => t.Trim()).Where(t => t.Length > 0).Take(5).ToArray();
        if (clean.Length == 0) return ([], []);
        var variantIds = new HashSet<Guid>();
        var sellerIds = new HashSet<Guid>();
        foreach (var term in clean)
        {
            foreach (var id in await catalog.SearchVariantIdsAsync(term, 2000, token)) variantIds.Add(id);
            foreach (var id in await parties.SearchIdsByDisplayNameAsync(term, 500, token)) sellerIds.Add(id);
        }
        return (variantIds.ToArray(), sellerIds.ToArray());
    }

    private async Task<OfferItemScopeFilter> WithSearchAsync(OfferItemScopeFilter filter, IReadOnlyList<string>? terms, CancellationToken token)
    {
        if (terms is not { Count: > 0 }) return filter;
        var (variantIds, sellerIds) = await SearchIdsAsync(terms, token);
        return filter with
        {
            SearchTerms = terms.Take(5).ToArray(),
            SearchVariantIds = variantIds,
            SearchSellerIds = sellerIds,
        };
    }

    private sealed class DynamicAccumulator
    {
        public bool Impossible;
        public bool CatalogueUsed;
        public bool SellerUsed;
        public bool PriceUsed;
        public HashSet<Guid> IncludeProducts = [];
        public HashSet<Guid> ExcludeProducts = [];
        public bool IncludeProductsSet;
        public HashSet<Guid> IncludeVariants = [];
        public HashSet<Guid> ExcludeVariants = [];
        public bool IncludeVariantsSet;
        public HashSet<Guid> IncludeBrands = [];
        public HashSet<Guid> ExcludeBrands = [];
        public bool IncludeBrandsSet;
        public HashSet<Guid> IncludeCategories = [];
        public HashSet<Guid> ExcludeCategories = [];
        public bool IncludeCategoriesSet;
        public HashSet<Guid> IncludeSellers = [];
        public HashSet<Guid> ExcludeSellers = [];
        public bool IncludeSellersSet;
        public decimal? Min;
        public decimal? Max;
        public decimal? StrictlyAbove;
        public decimal? StrictlyBelow;
        public decimal? ExcludeExact;
        public int ExcludeExactCount;
        public List<string> Issues = [];

        public CatalogItemScopeVariantFilter ToCatalogFilter() => new(
            IncludeProductsSet ? IncludeProducts : null, ExcludeProducts.Count > 0 ? ExcludeProducts : null,
            IncludeVariantsSet ? IncludeVariants : null, ExcludeVariants.Count > 0 ? ExcludeVariants : null,
            IncludeBrandsSet ? IncludeBrands : null, ExcludeBrands.Count > 0 ? ExcludeBrands : null,
            IncludeCategoriesSet ? IncludeCategories : null, ExcludeCategories.Count > 0 ? ExcludeCategories : null);
    }

    internal static bool ConstantSelectionMatches(string? op, IReadOnlyList<string>? refs, string value)
    {
        if (refs is not { Count: > 0 }) return false;
        var list = refs.Select(r => r.Trim().ToLowerInvariant()).Where(r => r.Length > 0).ToArray();
        if (list.Length == 0) return false;
        var v = value.Trim().ToLowerInvariant();
        return op switch
        {
            "any" => list.Contains(v),
            "all" => list.All(x => x == v),
            "none" => !list.Contains(v),
            "eq" => list[0] == v,
            "ne" => list[0] != v,
            _ => false,
        };
    }

    private static bool ApplySelection(HashSet<Guid> include, ref bool includeSet, HashSet<Guid> exclude, bool combine, string? op, IReadOnlyList<string>? refs, bool intersectInclude)
    {
        var parsed = new List<Guid>();
        foreach (var raw in refs ?? [])
        {
            if (!Guid.TryParse(raw, out var id) || id == Guid.Empty) return false;
            parsed.Add(id);
        }
        if (parsed.Count == 0) return false;
        switch (op)
        {
            case "any":
                if (intersectInclude && combine && includeSet) include.IntersectWith(parsed);
                else { include.UnionWith(parsed); includeSet = true; }
                return include.Count > 0;
            case "all":
                if (parsed.Distinct().Count() > 1) return false;
                if (intersectInclude && combine && includeSet) include.IntersectWith(parsed);
                else { include.UnionWith(parsed); includeSet = true; }
                return include.Count > 0;
            case "none":
                exclude.UnionWith(parsed);
                return true;
            case "eq":
                if (intersectInclude && combine && includeSet) include.IntersectWith([parsed[0]]);
                else { include.UnionWith([parsed[0]]); includeSet = true; }
                return include.Count > 0;
            case "ne":
                exclude.UnionWith([parsed[0]]);
                return true;
            default:
                return false;
        }
    }

    private bool TryExtractConjunction(PromotionItemScopeSelector node, ScopeContext ctx, DynamicAccumulator acc)
    {
        if (node.Kind == "group")
        {
            if (node.Operator != "all" || node.Children is not { Count: > 0 }) return false;
            foreach (var child in node.Children)
                if (!TryExtractConjunction(child, ctx, acc)) return false;
            return true;
        }
        if (node.Kind != "leaf" || node.Field is null) return false;
        var op = node.LeafOperator;
        switch (node.Field)
        {
            case "product":
                acc.CatalogueUsed = true;
                if (!ApplySelection(acc.IncludeProducts, ref acc.IncludeProductsSet, acc.ExcludeProducts, true, op, node.RefIds, true)) return false;
                return true;
            case "variant":
                acc.CatalogueUsed = true;
                if (!ApplySelection(acc.IncludeVariants, ref acc.IncludeVariantsSet, acc.ExcludeVariants, true, op, node.RefIds, true)) return false;
                return true;
            case "brand":
                acc.CatalogueUsed = true;
                if (!ApplySelection(acc.IncludeBrands, ref acc.IncludeBrandsSet, acc.ExcludeBrands, true, op, node.RefIds, true)) return false;
                return true;
            case "category":
                acc.CatalogueUsed = true;
                if (!ApplySelection(acc.IncludeCategories, ref acc.IncludeCategoriesSet, acc.ExcludeCategories, true, op, node.RefIds, true)) return false;
                return true;
            case "seller":
                acc.SellerUsed = true;
                if (!ApplySelection(acc.IncludeSellers, ref acc.IncludeSellersSet, acc.ExcludeSellers, true, op, node.RefIds, true)) return false;
                return true;
            case "market":
                if (!ConstantSelectionMatches(op, node.RefIds, ctx.Market)) acc.Impossible = true;
                return true;
            case "currency":
                if (!ConstantSelectionMatches(op, node.RefIds, ctx.Currency)) acc.Impossible = true;
                return true;
            case "salePrice":
            {
                if (!TryReadSalePrice(node, ctx.Currency, out var parsed) || parsed is null) return false;
                acc.PriceUsed = true;
                var threshold = parsed.Threshold;
                switch (parsed.Operator)
                {
                    case "gte": acc.Min = Math.Max(acc.Min ?? threshold, threshold); return true;
                    case "gt": acc.StrictlyAbove = Math.Max(acc.StrictlyAbove ?? threshold, threshold); return true;
                    case "lte": acc.Max = Math.Min(acc.Max ?? threshold, threshold); return true;
                    case "lt": acc.StrictlyBelow = Math.Min(acc.StrictlyBelow ?? threshold, threshold); return true;
                    case "between":
                        acc.Min = Math.Max(acc.Min ?? threshold, threshold);
                        acc.Max = Math.Min(acc.Max ?? parsed.UpperThreshold!.Value, parsed.UpperThreshold!.Value);
                        return true;
                    case "eq":
                        acc.Min = Math.Max(acc.Min ?? threshold, threshold);
                        acc.Max = Math.Min(acc.Max ?? threshold, threshold);
                        return acc.Min <= acc.Max;
                    case "ne":
                        if (++acc.ExcludeExactCount > 1) return false;
                        acc.ExcludeExact = threshold;
                        return true;
                    default: return false;
                }
            }
            default:
                return false;
        }
    }

    private static bool SelectionLeafMatches(string? op, IReadOnlyList<string>? refs, string? value)
    {
        if (value is null) return false;
        return ConstantSelectionMatches(op, refs, value);
    }

    private static bool SelectionListMatches(string? op, IReadOnlyList<string>? refs, IReadOnlyCollection<Guid> values)
    {
        if (refs is not { Count: > 0 }) return false;
        var parsed = new List<Guid>();
        foreach (var raw in refs)
        {
            if (!Guid.TryParse(raw, out var id) || id == Guid.Empty) return false;
            parsed.Add(id);
        }
        if (parsed.Count == 0) return false;
        var set = values.ToHashSet();
        return op switch
        {
            "any" => parsed.Any(set.Contains),
            "all" => parsed.All(set.Contains),
            "none" => !parsed.Any(set.Contains),
            "eq" => set.Contains(parsed[0]),
            "ne" => !set.Contains(parsed[0]),
            _ => false,
        };
    }

    private bool EvaluateSelector(PromotionItemScopeSelector node, OfferItemScopeRow row, CatalogItemScopeVariantFact? fact,
        decimal? price, ScopeContext ctx, List<string> issues)
    {
        if (node.Kind == "group")
        {
            if (node.Children is not { Count: > 0 }) return false;
            if (node.Operator == "all") return node.Children.All(child => EvaluateSelector(child, row, fact, price, ctx, issues));
            if (node.Operator == "any") return node.Children.Any(child => EvaluateSelector(child, row, fact, price, ctx, issues));
            if (node.Operator == "not" && node.Children.Count == 1) return !EvaluateSelector(node.Children[0], row, fact, price, ctx, issues);
            return false;
        }
        if (node.Kind != "leaf" || node.Field is null) return false;
        var op = node.LeafOperator;
        switch (node.Field)
        {
            case "product": return SelectionLeafMatches(op, node.RefIds, fact?.ProductId.ToString());
            case "variant": return SelectionLeafMatches(op, node.RefIds, row.CatalogVariantId.ToString());
            case "brand": return SelectionLeafMatches(op, node.RefIds, fact?.BrandId?.ToString());
            case "category": return fact is not null && SelectionListMatches(op, node.RefIds, fact.CategoryIds);
            case "seller": return SelectionLeafMatches(op, node.RefIds, row.SellerPartyId.ToString());
            case "market": return ConstantSelectionMatches(op, node.RefIds, ctx.Market);
            case "currency": return ConstantSelectionMatches(op, node.RefIds, ctx.Currency);
            case "salePrice":
                return price is decimal amount && TryReadSalePrice(node, ctx.Currency, out var operands)
                    && operands!.Matches(amount, ctx.Currency);
            case "attribute":
                if (!issues.Contains("scope-dynamic-invalid")) issues.Add("scope-dynamic-invalid");
                return false;
            default:
                return false;
        }
    }

    private enum ScopeOutcomeKind { Filter, Memory }
    private sealed record MatchedOutcome(
        string Status,
        IReadOnlyList<string> Issues,
        string Fingerprint,
        int ProductCount,
        int OfferCount,
        int SellerCount,
        IReadOnlyList<PromotionItemScopeProduct> Products,
        IReadOnlyList<Guid> SellerIds,
        ScopeOutcomeKind Kind,
        OfferItemScopeFilter? Filter,
        IReadOnlyList<OfferItemScopeRow>? Rows,
        IReadOnlyDictionary<Guid, CatalogItemScopeVariantFact>? Facts,
        int? QuantityDecimalPlaces = null, IReadOnlyList<PromotionItemScopeBundlePrice>? BundlePrices = null);

    private static string PrecisionFingerprint(int? precision) => "q" + (precision?.ToString() ?? "unknown");

    private async Task<MatchedOutcome> EmptyValidAsync(string mode, string reason, ScopeContext ctx, string? extra = null) =>
        new("valid", [], Hash(mode + "|empty|" + reason + "|" + (extra ?? "")), 0, 0, 0, [], [], ScopeOutcomeKind.Filter,
            new OfferItemScopeFilter(SellerIds: [Guid.Empty], OfferIds: [], Channel: ctx.Channel), null, null, QuantityDecimalPlaces: 0);

    private async Task<MatchedOutcome> BuildOutcomeAsync(Guid? ownerSellerId, ScopeContext ctx, PromotionItemScopeSpec scope, string locale, CancellationToken token)
    {
        var mode = (scope.Mode ?? "").Trim().ToLowerInvariant();
        if (scope.Direct?.BundleRevisions is not null)
            return await BuildMixedBundleOutcomeAsync(ownerSellerId, ctx, scope, locale, token);
        if (mode == "none") return new MatchedOutcome("invalid", ["scope-missing"], Hash("none"), 0, 0, 0, [], [], ScopeOutcomeKind.Filter, null, null, null);
        if (mode == "all")
        {
            var eligible = await prices.ListEligibleOfferIdsAsync(BasePriceFilter(ctx), token);
            var filter = await RestrictToCatalogVariantsAsync(SeedOfferFilter(ownerSellerId, ctx, eligible), token);
            return await FromFilterAsync(filter, "all|" + (ownerSellerId?.ToString() ?? "-") + "|" + eligible.Count, locale, ctx, token);
        }
        if (mode == "direct") return await BuildDirectOutcomeAsync(ownerSellerId, ctx, scope.Direct, locale, token);
        if (mode == "dynamic") return await BuildDynamicOutcomeAsync(ownerSellerId, ctx, scope.Dynamic, locale, token);
        return new MatchedOutcome("invalid", ["scope-dynamic-invalid"], Hash("invalid-mode"), 0, 0, 0, [], [], ScopeOutcomeKind.Filter, null, null, null);
    }

    private async Task<MatchedOutcome> FromFilterAsync(OfferItemScopeFilter filter, string fingerprintSeed, string locale, ScopeContext ctx, CancellationToken token)
    {
        var counts = await offers.CountActiveAsync(filter, token);
        if (counts.OfferCount == 0)
            return new MatchedOutcome("valid", [], Hash(fingerprintSeed + "|0|" + PrecisionFingerprint(0)), 0, 0, 0, [], [], ScopeOutcomeKind.Filter, filter, null, null, QuantityDecimalPlaces: 0);
        var variants = await offers.ListDistinctVariantIdsAsync(filter, token);
        var productSummary = await catalog.SummarizeProductsAsync(variants, locale, token);
        var precision = await catalog.GetQuantityPrecisionAsync(variants, token);
        var quantityDecimalPlaces = precision.Authoritative ? precision.MaxDecimalPlaces : null;
        var sellerIds = await offers.ListDistinctSellerIdsAsync(filter, SellerListTake, token);
        var products = productSummary.Products.Select(x => new PromotionItemScopeProduct(x.ProductId, x.Name)).ToArray();
        var fingerprint = Hash(fingerprintSeed + "|" + counts.OfferCount + "|" + productSummary.Count + "|" + counts.SellerCount + "|" + PrecisionFingerprint(quantityDecimalPlaces));
        return new MatchedOutcome("valid", [], fingerprint, productSummary.Count, counts.OfferCount, counts.SellerCount,
            products, sellerIds, ScopeOutcomeKind.Filter, filter, null, null, QuantityDecimalPlaces: quantityDecimalPlaces);
    }

    private async Task<MatchedOutcome> BuildDirectOutcomeAsync(Guid? ownerSellerId, ScopeContext ctx, PromotionItemScopeDirect? direct, string locale, CancellationToken token)
    {
        if (direct is null) return new MatchedOutcome("invalid", ["scope-empty"], Hash("direct-empty"), 0, 0, 0, [], [], ScopeOutcomeKind.Filter, null, null, null);
        var issues = new List<string>();
        var offerIds = new HashSet<Guid>(direct.OfferIds ?? []);
        var productIds = new HashSet<Guid>(direct.ProductIds ?? []);
        var variantIds = new HashSet<Guid>(direct.VariantIds ?? []);
        async Task AddSetAsync(PromotionItemScopeSelectionRef? setRef, string kind, HashSet<Guid> target)
        {
            if (setRef is null) return;
            try
            {
                var committedMembers = await ItemScopeCommittedReferenceReader.ReadAsync(
                    selections, ownerSellerId, ctx.Market, ctx.Currency, kind, setRef, token);
                target.UnionWith(committedMembers);
            }
            catch (ContractOperationException)
            {
                if (!issues.Contains("scope-invalid-reference")) issues.Add("scope-invalid-reference");
            }
        }
        await AddSetAsync(direct.OfferSet, "offer", offerIds);
        await AddSetAsync(direct.ProductSet, "product", productIds);
        await AddSetAsync(direct.VariantSet, "variant", variantIds);
        if (offerIds.Count + productIds.Count + variantIds.Count == 0 && direct.OfferSet is null && direct.ProductSet is null && direct.VariantSet is null)
            return new MatchedOutcome("invalid", ["scope-empty"], Hash("direct-empty"), 0, 0, 0, [], [], ScopeOutcomeKind.Filter, null, null, null);

        var eligible = await prices.ListEligibleOfferIdsAsync(BasePriceFilter(ctx), token);
        var eligibleSet = eligible.ToHashSet();
        var explicitValidOfferIds = new HashSet<Guid>();
        if (offerIds.Count > 0)
        {
            var candidate = offerIds.Where(eligibleSet.Contains).ToArray();
            var active = await offers.ListActiveAsync(new OfferItemScopeFilter(
                SellerIds: ownerSellerId is { } s ? [s] : null, OfferIds: candidate, Channel: ctx.Channel), token);
            var existingActiveVariants = (await catalog.ResolveExistingVariantIdsAsync(active.Select(row => row.CatalogVariantId).Distinct().ToArray(), token)).ToHashSet();
            foreach (var row in active.Where(row => existingActiveVariants.Contains(row.CatalogVariantId))) explicitValidOfferIds.Add(row.OfferId);
            if (explicitValidOfferIds.Count != offerIds.Count && !issues.Contains("scope-invalid-reference")) issues.Add("scope-invalid-reference");
        }
        var variantTargets = new HashSet<Guid>();
        if (productIds.Count > 0)
        {
            var existingProducts = (await catalog.ResolveExistingProductIdsAsync(productIds, token)).ToHashSet();
            if (existingProducts.Count != productIds.Count && !issues.Contains("scope-invalid-reference")) issues.Add("scope-invalid-reference");
            foreach (var variantId in await catalog.ResolveProductVariantIdsAsync(existingProducts, token)) variantTargets.Add(variantId);
        }
        if (variantIds.Count > 0)
        {
            var existingVariants = (await catalog.ResolveExistingVariantIdsAsync(variantIds, token)).ToHashSet();
            if (existingVariants.Count != variantIds.Count && !issues.Contains("scope-invalid-reference")) issues.Add("scope-invalid-reference");
            variantTargets.UnionWith(existingVariants);
        }
        var finalOfferIds = new HashSet<Guid>(explicitValidOfferIds);
        if (variantTargets.Count > 0)
        {
            var variantFilter = new OfferItemScopeFilter(
                SellerIds: ownerSellerId is { } s2 ? [s2] : null,
                VariantIds: variantTargets,
                OfferIds: eligible,
                Channel: ctx.Channel);
            foreach (var id in await offers.ListOfferIdsAsync(variantFilter, null, token)) finalOfferIds.Add(id);
        }
        var status = issues.Count > 0 ? "invalid" : "valid";
        if (status == "valid" && finalOfferIds.Count == 0)
            return new MatchedOutcome("valid", [], Hash("direct|zero|" + offerIds.Count + "|" + productIds.Count + "|" + variantIds.Count + "|" + PrecisionFingerprint(0)), 0, 0, 0, [], [],
                ScopeOutcomeKind.Filter, new OfferItemScopeFilter(SellerIds: [Guid.Empty], OfferIds: [], Channel: ctx.Channel), null, null, QuantityDecimalPlaces: 0);
        var finalFilter = new OfferItemScopeFilter(
            SellerIds: ownerSellerId is { } s3 ? [s3] : null,
            OfferIds: finalOfferIds,
            Channel: ctx.Channel);
        var seed = "direct|" + (ownerSellerId?.ToString() ?? "-") + "|" + offerIds.Count + "|" + productIds.Count + "|" + variantIds.Count + "|" + finalOfferIds.Count;
        if (status == "invalid")
        {
            var outcome = await FromFilterAsync(finalFilter, seed, locale, ctx, token);
            return outcome with { Status = "invalid", Issues = issues };
        }
        return await FromFilterAsync(finalFilter, seed, locale, ctx, token);
    }

    private async Task<MatchedOutcome> BuildDynamicOutcomeAsync(Guid? ownerSellerId, ScopeContext ctx, PromotionItemScopeSelector? selector, string locale, CancellationToken token)
    {
        if (selector is null || !ValidateDynamicSelector(selector, ctx.Currency, out var containsPrice))
            return new MatchedOutcome("invalid", ["scope-dynamic-invalid"], Hash("dynamic-invalid"), 0, 0, 0, [], [], ScopeOutcomeKind.Filter, null, null, null);
        var acc = new DynamicAccumulator();
        bool pushdown;
        try { pushdown = TryExtractConjunction(selector, ctx, acc); }
        catch { pushdown = false; }
        if (pushdown && !containsPrice)
        {
            if (acc.Impossible) return await EmptyValidAsync("dynamic", "impossible", ctx);
            var priceFilter = BasePriceFilter(ctx) with
            {
                MinInclusive = acc.Min, MaxInclusive = acc.Max, StrictlyAbove = acc.StrictlyAbove,
                StrictlyBelow = acc.StrictlyBelow, ExcludeExact = acc.ExcludeExact,
            };
            var eligible = await prices.ListEligibleOfferIdsAsync(priceFilter, token);
            IReadOnlyList<Guid>? catalogVariants = null;
            if (acc.CatalogueUsed)
            {
                catalogVariants = await catalog.QueryVariantIdsAsync(acc.ToCatalogFilter(), token);
                if (catalogVariants.Count == 0) return await EmptyValidAsync("dynamic", "no-catalog-variants", ctx);
            }
            IReadOnlyCollection<Guid>? sellerInclude = null;
            if (ownerSellerId is { } owner)
            {
                if (acc.IncludeSellersSet) acc.IncludeSellers.IntersectWith([owner]);
                else { acc.IncludeSellers.Add(owner); acc.IncludeSellersSet = true; }
                if (acc.IncludeSellers.Count == 0) return await EmptyValidAsync("dynamic", "seller-none", ctx);
            }
            if (acc.IncludeSellersSet) sellerInclude = acc.IncludeSellers;
            var filter = new OfferItemScopeFilter(
                SellerIds: sellerInclude,
                ExcludeSellerIds: acc.ExcludeSellers.Count > 0 ? acc.ExcludeSellers : null,
                VariantIds: catalogVariants,
                OfferIds: eligible,
                Channel: ctx.Channel);
            filter = await RestrictToCatalogVariantsAsync(filter, token);
            var seed = "dynamic|" + (ownerSellerId?.ToString() ?? "-") + "|" + Hash(SelectorCanonical(selector) + "|" + string.Join(',', eligible.Take(5)) + "|" + eligible.Count);
            return await FromFilterAsync(filter, seed, locale, ctx, token);
        }

        // Price predicates and general boolean selectors share the persisted matcher's
        // bounded owner acquisition. The read model remains memory-backed, so reject
        // an over-limit match explicitly instead of truncating a valid population.
        var filterForPages = new OfferItemScopeFilter(
            SellerIds: ownerSellerId is { } ownerForPages ? [ownerForPages] : null, Channel: ctx.Channel);
        var matched = new List<OfferItemScopeRow>();
        var facts = new Dictionary<Guid, CatalogItemScopeVariantFact>();
        var matchedIds = new HashSet<Guid>();
        var issues = new List<string>();
        MatchedOutcome Rejected(string code) => new("invalid", [code], Hash("dynamic|" + code),
            0, 0, 0, [], [], ScopeOutcomeKind.Memory, null, [], null);
        await foreach (var rows in ActiveOfferPagesAsync(filterForPages, token))
        {
            var priceMap = await prices.GetEligiblePricesAsync(rows.Select(x => x.OfferId).ToArray(), BasePriceFilter(ctx), token);
            var eligible = rows.Where(row => priceMap.ContainsKey(row.OfferId)).ToArray();
            if (eligible.Length == 0) continue;
            var variants = eligible.Select(x => x.CatalogVariantId).Distinct().ToArray();
            var existing = (await catalog.ResolveExistingVariantIdsAsync(variants, token)).ToHashSet();
            if (existing.Count == 0) continue;
            var pageFacts = (await catalog.GetVariantFactsAsync(existing.ToArray(), locale, token)).ToDictionary(x => x.VariantId);
            if (existing.Any(id => !pageFacts.ContainsKey(id))) return Rejected("scope-dynamic-invalid");
            foreach (var row in eligible)
            {
                if (!existing.Contains(row.CatalogVariantId)) continue;
                var fact = pageFacts[row.CatalogVariantId];
                var price = priceMap[row.OfferId];
                if (price is null || price.OfferId != row.OfferId || price.Amount < 0 || price.Currency != ctx.Currency)
                    return Rejected("scope-dynamic-invalid");
                if (!EvaluateSelector(selector, row, fact, price.Amount, ctx, issues)) continue;
                if (!matchedIds.Add(row.OfferId) || matched.Count == InitialDynamicMatchedLimit)
                    return Rejected("scope-unavailable");
                matched.Add(row);
                facts[row.CatalogVariantId] = fact;
            }
            if (issues.Count > 0) return Rejected("scope-dynamic-invalid");
        }
        var matchedVariants = matched.Select(x => x.CatalogVariantId).Distinct().ToArray();
        var summary = await catalog.SummarizeProductsAsync(matchedVariants, locale, token);
        var precision = await catalog.GetQuantityPrecisionAsync(matchedVariants, token);
        var quantityDecimalPlaces = precision.Authoritative ? precision.MaxDecimalPlaces : null;
        var distinctSellers = matched.Select(x => x.SellerPartyId).Distinct().OrderBy(x => x).ToArray();
        var fingerprint = Hash("dynamic-memory|" + (ownerSellerId?.ToString() ?? "-") + "|" + SelectorCanonical(selector) + "|" + matched.Count + "|" + summary.Count + "|" + distinctSellers.Length + "|" + PrecisionFingerprint(quantityDecimalPlaces));
        return new MatchedOutcome("valid", [], fingerprint, summary.Count, matched.Count, distinctSellers.Length,
            summary.Products.Select(x => new PromotionItemScopeProduct(x.ProductId, x.Name)).ToArray(),
            distinctSellers.Take(SellerListTake).ToArray(), ScopeOutcomeKind.Memory, null, matched, facts, QuantityDecimalPlaces: quantityDecimalPlaces);
    }

    private static string SelectorCanonical(PromotionItemScopeSelector node)
    {
        var builder = new StringBuilder();
        void Walk(PromotionItemScopeSelector n)
        {
            builder.Append('(').Append(n.Kind).Append(':').Append(n.Operator ?? "").Append(':').Append(n.Field ?? "").Append(':').Append(n.LeafOperator ?? "").Append(':');
            builder.Append(string.Join(',', (n.RefIds ?? []).Select(r => r.Trim().ToLowerInvariant()).OrderBy(r => r, StringComparer.Ordinal)));
            if (n.Field == "salePrice" && n.Currency is { } currency && TryReadSalePrice(n, currency, out var price))
                builder.Append(':').Append(price!.Threshold.ToString("G29", CultureInfo.InvariantCulture))
                    .Append(':').Append(price.UpperThreshold?.ToString("G29", CultureInfo.InvariantCulture) ?? "").Append(':').Append(currency);
            else
                builder.Append(':').Append(n.From ?? "").Append(':').Append(n.To ?? "").Append(':').Append(n.Currency ?? "");
            foreach (var child in n.Children ?? []) Walk(child);
            builder.Append(')');
        }
        Walk(node);
        return builder.ToString();
    }

    public async Task<PromotionItemScopeResult> ResolveAsync(PromotionItemScopeResolveRequest request, CancellationToken token)
    {
        var ctx = Context(request.Currency);
        var locale = string.IsNullOrWhiteSpace(request.Locale) ? "fa-IR" : request.Locale.Trim();
        var outcome = await BuildOutcomeAsync(request.OwnerSellerId, ctx, request.Scope, locale, token);
        int? eligibleCount = null; int? ineligibleCount = null;
        if (outcome.Status == "valid" && request.StrictlyAbovePrice is { } target)
        {
            if (outcome.BundlePrices is { Count: > 0 }) Invalid(); // Items matrix only; never treat a bundle as a component Offer.
            var strictOutcome = await ResolveStrictAsync(request, target, ctx, locale, outcome, token);
            eligibleCount = strictOutcome;
            ineligibleCount = Math.Max(0, outcome.OfferCount - strictOutcome);
        }
        return new PromotionItemScopeResult(outcome.Status, outcome.Issues, outcome.Fingerprint,
            outcome.ProductCount, outcome.OfferCount, outcome.SellerCount, outcome.Products, outcome.SellerIds,
            eligibleCount, ineligibleCount, outcome.Status == "valid" ? outcome.QuantityDecimalPlaces : null,
            outcome.BundlePrices);
    }

    private async Task<int> ResolveStrictAsync(PromotionItemScopeResolveRequest request, decimal target, ScopeContext ctx, string locale, MatchedOutcome baseOutcome, CancellationToken token)
    {
        if (request.Scope.Mode == "direct")
        {
            // Direct membership is unchanged by the price policy; count eligible offers among matched ones.
            var eligible = await prices.ListEligibleOfferIdsAsync(BasePriceFilter(ctx) with { StrictlyAbove = target }, token);
            var eligibleSet = eligible.ToHashSet();
            if (baseOutcome.Kind == ScopeOutcomeKind.Filter && baseOutcome.Filter is { } filter)
            {
                var ids = filter.OfferIds is { } current ? current.Where(eligibleSet.Contains).ToArray() : eligible;
                var count = await offers.CountActiveAsync(filter with { OfferIds = ids }, token);
                return count.OfferCount;
            }
            if (baseOutcome.Rows is { } rows) return rows.Count(row => eligibleSet.Contains(row.OfferId));
            return 0;
        }
        if (request.Scope.Mode == "all" || request.Scope.Mode == "dynamic")
        {
            // Re-run dynamic/all resolution with the strict price filter.
            if (request.Scope.Mode == "all")
            {
                var eligible = await prices.ListEligibleOfferIdsAsync(BasePriceFilter(ctx) with { StrictlyAbove = target }, token);
                var strictFilter = await RestrictToCatalogVariantsAsync(SeedOfferFilter(request.OwnerSellerId, ctx, eligible), token);
                var count = await offers.CountActiveAsync(strictFilter, token);
                return count.OfferCount;
            }
            if (baseOutcome.Rows is { } memoryRows)
            {
                var count = 0;
                foreach (var batch in memoryRows.Chunk(MatchedPageSize))
                {
                    var eligible = await prices.GetEligiblePricesAsync(batch.Select(row => row.OfferId).ToArray(),
                        BasePriceFilter(ctx) with { StrictlyAbove = target }, token);
                    count += batch.Count(row => eligible.ContainsKey(row.OfferId));
                }
                return count;
            }
            var acc = new DynamicAccumulator();
            if (TryExtractConjunction(request.Scope.Dynamic!, ctx, acc))
            {
                if (acc.Impossible) return 0;
                var priceFilter = BasePriceFilter(ctx) with
                {
                    MinInclusive = acc.Min, MaxInclusive = acc.Max,
                    StrictlyAbove = Math.Max(acc.StrictlyAbove ?? decimal.MinValue, target) is var v && acc.StrictlyAbove is not null ? Math.Max(acc.StrictlyAbove.Value, target) : target,
                    StrictlyBelow = acc.StrictlyBelow, ExcludeExact = acc.ExcludeExact,
                };
                var eligible = await prices.ListEligibleOfferIdsAsync(priceFilter, token);
                IReadOnlyList<Guid>? catalogVariants = acc.CatalogueUsed ? await catalog.QueryVariantIdsAsync(acc.ToCatalogFilter(), token) : null;
                if (catalogVariants is { Count: 0 }) return 0;
                IReadOnlyCollection<Guid>? sellerInclude = null;
                if (request.OwnerSellerId is { } owner)
                {
                    if (acc.IncludeSellersSet) acc.IncludeSellers.IntersectWith([owner]);
                    else acc.IncludeSellers.Add(owner);
                    if (acc.IncludeSellers.Count == 0) return 0;
                }
                if (acc.IncludeSellersSet) sellerInclude = acc.IncludeSellers;
                var filter = new OfferItemScopeFilter(SellerIds: sellerInclude, ExcludeSellerIds: acc.ExcludeSellers.Count > 0 ? acc.ExcludeSellers : null, VariantIds: catalogVariants, OfferIds: eligible, Channel: ctx.Channel);
                filter = await RestrictToCatalogVariantsAsync(filter, token);
                return (await offers.CountActiveAsync(filter, token)).OfferCount;
            }
        }
        return 0;
    }

    public Task<PromotionItemScopeResult> ResolvePriceEligibilityAsync(PromotionItemScopeEligibilityRequest request, CancellationToken token) =>
        ResolveAsync(new PromotionItemScopeResolveRequest(request.OwnerSellerId, request.Currency, request.Locale, request.Scope, request.StrictlyAbovePrice), token);

    private async Task<IReadOnlyList<PromotionItemScopeMatchedRow>> EnrichRowsAsync(IReadOnlyList<OfferItemScopeRow> rows, ScopeContext ctx, string locale, CancellationToken token)
    {
        if (rows.Count == 0) return [];
        var variantIds = rows.Select(x => x.CatalogVariantId).Distinct().ToArray();
        var presentations = await offerRead.GetOfferPresentationsAsync(variantIds, token, locale);
        var sellerIds = rows.Select(x => x.SellerPartyId).Distinct().ToArray();
        var sellerNames = await parties.GetDisplayNamesAsync(sellerIds, token);
        var offerIds = rows.Select(x => x.OfferId).ToArray();
        var pricesMap = await prices.GetEligiblePricesAsync(offerIds, BasePriceFilter(ctx), token);
        return rows.Select(row =>
        {
            presentations.TryGetValue(row.CatalogVariantId, out var presentation);
            pricesMap.TryGetValue(row.OfferId, out var price);
            return new PromotionItemScopeMatchedRow(
                row.OfferId,
                presentation?.ProductId ?? Guid.Empty,
                presentation?.ProductTitle ?? "",
                presentation?.VariantLabel,
                row.SellerPartyId,
                sellerNames.GetValueOrDefault(row.SellerPartyId) ?? row.SellerPartyId.ToString(),
                row.SellerSku,
                price?.Amount ?? 0,
                price?.Currency ?? ctx.Currency);
        }).ToArray();
    }

    public async Task<PromotionItemScopeMatchedResult> QueryMatchedAsync(PromotionItemScopeMatchedRequest request, CancellationToken token)
    {
        var ctx = Context(request.Currency);
        var locale = string.IsNullOrWhiteSpace(request.Locale) ? "fa-IR" : request.Locale.Trim();
        var page = Math.Clamp(request.Page, 1, 100000);
        var outcome = await BuildOutcomeAsync(request.OwnerSellerId, ctx, request.Scope, locale, token);
        if (outcome.Status != "valid")
            return new PromotionItemScopeMatchedResult(outcome.Status, outcome.Issues, outcome.Fingerprint, 0, page, MatchedPageSize, []);
        var terms = string.IsNullOrWhiteSpace(request.Search) ? [] : new[] { request.Search.Trim() };
        if (outcome.Kind == ScopeOutcomeKind.Filter)
        {
            if (outcome.Filter is null || (outcome.Filter.OfferIds is { Count: 0 }))
                return new PromotionItemScopeMatchedResult("valid", [], outcome.Fingerprint, 0, page, MatchedPageSize, []);
            var filter = await WithSearchAsync(outcome.Filter, terms, token);
            var pageResult = await offers.QueryActiveAsync(filter, page, MatchedPageSize, token);
            var rows = await EnrichRowsAsync(pageResult.Rows, ctx, locale, token);
            return new PromotionItemScopeMatchedResult("valid", [], outcome.Fingerprint, pageResult.Counts.OfferCount, page, MatchedPageSize, rows);
        }
        var memoryRows = outcome.Rows ?? [];
        if (terms.Length > 0)
        {
            var (searchVariants, searchSellers) = await SearchIdsAsync(terms, token);
            var variantSet = searchVariants.ToHashSet();
            var sellerSet = searchSellers.ToHashSet();
            var term = terms[0].ToLowerInvariant();
            memoryRows = memoryRows.Where(row =>
                (row.SellerSku != null && row.SellerSku.ToLowerInvariant().Contains(term))
                || variantSet.Contains(row.CatalogVariantId)
                || sellerSet.Contains(row.SellerPartyId)).ToArray();
        }
        var total = memoryRows.Count;
        var pageRows = memoryRows.Skip((page - 1) * MatchedPageSize).Take(MatchedPageSize).ToArray();
        var enriched = await EnrichRowsAsync(pageRows, ctx, locale, token);
        return new PromotionItemScopeMatchedResult("valid", [], outcome.Fingerprint, total, page, MatchedPageSize, enriched);
    }

    public async Task<PromotionItemScopeSellerRosterResult> QuerySellerRosterAsync(
        PromotionItemScopeSellerRosterRequest request, CancellationToken token)
    {
        const int rosterPageSize = RosterPageSize;
        if (request.Page is < 1 or > 100000)
            throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionInvalid);
        var ctx = Context(request.Currency);
        var locale = string.IsNullOrWhiteSpace(request.Locale) ? "fa-IR" : request.Locale.Trim();
        var outcome = await BuildOutcomeAsync(request.OwnerSellerId, ctx, request.Scope, locale, token);
        if (outcome.Status != "valid")
            return new PromotionItemScopeSellerRosterResult(outcome.Status, outcome.Issues, 0, request.Page, rosterPageSize, []);

        var term = (request.Search ?? "").Trim();
        if (term.Length > 64) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionInvalid);
        var restricted = string.IsNullOrEmpty(term) ? null : await SearchSellerIdsForRosterAsync(term, token);
        IReadOnlyList<Guid> sellerIds;
        int total;
        if (outcome.BundlePrices is { Count: > 0 })
        {
            var ids = outcome.SellerIds.Where(id => restricted is null || restricted.Contains(id)).OrderBy(id => id).ToArray();
            total = ids.Length;
            sellerIds = ids.Skip((request.Page - 1) * rosterPageSize).Take(rosterPageSize).ToArray();
        }
        else if (outcome.Kind == ScopeOutcomeKind.Filter && outcome.Filter is not null)
        {
            var page = await offers.QueryDistinctSellerIdsPagedAsync(outcome.Filter, restricted, request.Page, rosterPageSize, token);
            sellerIds = page.SellerIds;
            total = page.TotalCount;
        }
        else if (outcome.Rows is { } matched)
        {
            // Complex dynamic scopes already have the exact matched rows on the server.
            var ids = matched.Select(x => x.SellerPartyId).Distinct();
            if (restricted is not null)
            {
                var allowed = restricted.ToHashSet();
                ids = ids.Where(allowed.Contains);
            }
            var sorted = ids.OrderBy(x => x).ToArray();
            total = sorted.Length;
            sellerIds = sorted.Skip((request.Page - 1) * rosterPageSize).Take(rosterPageSize).ToArray();
        }
        else
        {
            return new PromotionItemScopeSellerRosterResult("invalid", ["scope-not-enumerable"], 0, request.Page, rosterPageSize, []);
        }

        if (sellerIds.Count == 0)
            return new PromotionItemScopeSellerRosterResult("valid", [], total, request.Page, rosterPageSize, []);
        var names = await parties.GetDisplayNamesAsync(sellerIds, token);
        if (sellerIds.Any(id => string.IsNullOrWhiteSpace(names.GetValueOrDefault(id))))
            return new PromotionItemScopeSellerRosterResult("invalid", ["scope-seller-name-unavailable"], 0, request.Page, rosterPageSize, []);
        var rows = sellerIds.Select(id => new PromotionItemScopeSellerRosterRow(id, names[id],
            [PromotionParticipationRoles.Selling])).ToArray();
        return new PromotionItemScopeSellerRosterResult("valid", [], total, request.Page, rosterPageSize, rows);
    }

    private async Task<IReadOnlyCollection<Guid>> SearchSellerIdsForRosterAsync(string term, CancellationToken token)
    {
        // The party directory caps a name search; widen deterministically so a search beyond the first
        // page of the roster is still authoritative. Empty means genuinely no party name matched.
        var matches = await parties.SearchIdsByDisplayNameAsync(term, RosterSearchTake, token);
        if (matches.Count >= RosterSearchTake)
            throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionInvalid);
        return matches.Count == 0 ? [] : matches.Distinct().ToArray();
    }

    public async Task<IReadOnlyList<Guid>> ListAllEligibleSellerIdsAsync(
        Guid? ownerSellerId, string currency, PromotionItemScopeSpec scope, CancellationToken token)
    {
        var ctx = Context(currency);
        var outcome = await BuildOutcomeAsync(ownerSellerId, ctx, scope, "fa-IR", token);
        if (outcome.Status != "valid")
            throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionInvalid);
        if (outcome.BundlePrices is { Count: > 0 }) return outcome.SellerIds;
        // The recipient snapshot must be the exact distinct population the resolver evaluated, never the
        // legacy 20-capped SellerIds. Filter-kind outcomes enumerate the authoritative base filter; the
        // rare memory-kind fallback derives the full set from the already-materialized matched rows.
        if (outcome.Kind == ScopeOutcomeKind.Filter && outcome.Filter is not null)
            return await offers.ListAllDistinctSellerIdsAsync(outcome.Filter, token);
        if (outcome.Rows is { } rows)
            return rows.Select(x => x.SellerPartyId).Distinct().OrderBy(x => x).ToArray();
        return [];
    }

    /// <summary>Recipient-only direct resolution. Each batch is validated using existing owner ports;
    /// no whole-market eligible-price array or whole direct ID union is built.</summary>
    public async Task<IReadOnlyList<Guid>> ListEligibleSellersFromDirectBatchesAsync(Guid? ownerSellerId, string currency,
        IAsyncEnumerable<PromotionItemScopeDirect> batches, CancellationToken token)
    {
        var sellerIds = new HashSet<Guid>();
        await VisitDirectEligibleRowsAsync(ownerSellerId, Context(currency), batches, (rows, _) =>
        {
            sellerIds.UnionWith(rows.Select(x => x.SellerPartyId));
            return Task.FromResult(true);
        }, token);
        return sellerIds.OrderBy(x => x).ToArray();
    }

    // Reuse the existing F07 bounded direct admission and candidate pages for qualification.
    private async Task<bool> VisitDirectEligibleRowsAsync(Guid? ownerSellerId, ScopeContext ctx,
        IAsyncEnumerable<PromotionItemScopeDirect> batches,
        Func<IReadOnlyList<OfferItemScopeRow>, IReadOnlyDictionary<Guid, PriceItemScopeValue>, Task<bool>> visit, CancellationToken token)
    {
        var owner = ownerSellerId is { } seller ? new[] { seller } : null;
        await foreach (var batch in batches.WithCancellation(token))
        {
            var offerIds = batch.OfferIds ?? Array.Empty<Guid>();
            var productIds = batch.ProductIds ?? Array.Empty<Guid>();
            var variantIds = batch.VariantIds ?? Array.Empty<Guid>();
            if (batch.OfferSet is not null || batch.ProductSet is not null || batch.VariantSet is not null
                || offerIds.Count + productIds.Count + variantIds.Count is < 1 or > 200
                || offerIds.Concat(productIds).Concat(variantIds).Any(x => x == Guid.Empty))
                Invalid();
            if (offerIds.Count > 0)
            {
                // A directly selected Offer is invalid unless every identity is eligible,
                // active in the authorized lane, and still has its Catalog variant.
                var rows = await offers.ListActiveAsync(new OfferItemScopeFilter(SellerIds: owner,
                    OfferIds: offerIds.ToArray(), Channel: ctx.Channel), token);
                var eligible = await prices.GetEligiblePricesAsync(offerIds.ToArray(), BasePriceFilter(ctx), token);
                var existing = (await catalog.ResolveExistingVariantIdsAsync(rows.Select(x => x.CatalogVariantId)
                    .Distinct().ToArray(), token)).ToHashSet();
                var admitted = rows.Where(x => eligible.ContainsKey(x.OfferId) && existing.Contains(x.CatalogVariantId)).ToArray();
                if (!admitted.Select(x => x.OfferId).ToHashSet().SetEquals(offerIds)) Invalid();
                if (!await visit(admitted, eligible)) return false;
            }
            if (productIds.Count > 0)
            {
                var existing = await catalog.ResolveExistingProductIdsAsync(productIds.ToArray(), token);
                if (!existing.ToHashSet().SetEquals(productIds)) Invalid();
                var variants = await catalog.ResolveProductVariantIdsAsync(existing.ToArray(), token);
                foreach (var chunk in variants.Distinct().Chunk(200))
                    if (!await VisitVariantRowsAsync(chunk)) return false;
            }
            if (variantIds.Count > 0)
            {
                var existing = await catalog.ResolveExistingVariantIdsAsync(variantIds.ToArray(), token);
                if (!existing.ToHashSet().SetEquals(variantIds)) Invalid();
                if (!await VisitVariantRowsAsync(existing.ToArray())) return false;
            }
        }
        return true;

        async Task<bool> VisitVariantRowsAsync(IReadOnlyCollection<Guid> variants)
        {
            if (variants.Count == 0) return true;
            var filter = new OfferItemScopeFilter(SellerIds: owner, VariantIds: variants, Channel: ctx.Channel);
            await foreach (var rows in ActiveOfferPagesAsync(filter, token))
            {
                var eligible = await prices.GetEligiblePricesAsync(rows.Select(x => x.OfferId).ToArray(),
                    BasePriceFilter(ctx), token);
                if (!await visit(rows.Where(x => eligible.ContainsKey(x.OfferId)).ToArray(), eligible)) return false;
            }
            return true;
        }
    }

    /// <summary>Large stored Dynamic recipient derivation: one active Offer page at a time,
    /// bounded Pricing/Catalog facts and exact Promotion membership probes.</summary>
    public async Task<IReadOnlyList<Guid>> ListEligibleSellersFromStoredDynamicAsync(Guid? ownerSellerId,
        string currency, PromotionStoredScopeSelector selector, IPromotionStoredScopeProbe probe, CancellationToken token)
    {
        var sellerIds = new HashSet<Guid>();
        await VisitStoredDynamicAsync(ownerSellerId, Context(currency), selector, probe, candidate =>
        {
            sellerIds.Add(candidate.SellerId);
            return true;
        }, token);
        return sellerIds.OrderBy(x => x).ToArray();
    }

    private async Task<bool> VisitStoredDynamicAsync(Guid? ownerSellerId, ScopeContext ctx,
        PromotionStoredScopeSelector selector, IPromotionStoredScopeProbe probe,
        Func<StoredScopeCandidate, bool> visit, CancellationToken token,
        Func<IReadOnlyList<StoredScopeCandidate>, Task<bool>>? visitPage = null)
    {
        var matcher = await StoredScopeMatcher.PrepareAsync(selector, probe, ctx.Market, ctx.Currency, token);
        var filter = new OfferItemScopeFilter(SellerIds: ownerSellerId is { } owner ? [owner] : null,
            Channel: ctx.Channel);
        await foreach (var rows in ActiveOfferPagesAsync(filter, token))
        {
            var eligiblePrices = await prices.GetEligiblePricesAsync(rows.Select(x => x.OfferId).ToArray(),
                BasePriceFilter(ctx), token);
            var eligible = rows.Where(x => eligiblePrices.ContainsKey(x.OfferId)).ToArray();
            if (eligible.Length == 0) continue;
            var variantIds = eligible.Select(x => x.CatalogVariantId).Distinct().ToArray();
            var existing = (await catalog.ResolveExistingVariantIdsAsync(variantIds, token)).ToHashSet();
            if (existing.Count == 0) continue;
            var facts = (await catalog.GetVariantFactsAsync(existing.ToArray(), "fa-IR", token)).ToDictionary(x => x.VariantId);
            if (existing.Any(id => !facts.ContainsKey(id))) Invalid();
            var candidates = eligible.Where(row => existing.Contains(row.CatalogVariantId)).Select(row =>
            {
                var fact = facts[row.CatalogVariantId];
                var price = eligiblePrices[row.OfferId];
                if (price is null || price.OfferId != row.OfferId) throw StoredScopeMatcher.Invalid();
                return new StoredScopeCandidate(fact.ProductId, row.CatalogVariantId, fact.BrandId,
                    row.SellerPartyId, fact.CategoryIds, price.Amount, price.Currency, row.OfferId);
            }).ToArray();
            var keys = candidates.SelectMany(x => x.CategoryIds.Concat(new[] {
                x.ProductId, x.VariantId, x.SellerId, x.BrandId ?? Guid.Empty
            })).Where(x => x != Guid.Empty).Distinct().ToArray();
            var matched = await probe.ReadMatchesAsync(keys, token);
            if (visitPage is not null)
            {
                if (!await visitPage(candidates.Where(candidate => matcher.Matches(candidate, matched)).ToArray()))
                    return false;
            }
            else
                foreach (var candidate in candidates)
                    if (matcher.Matches(candidate, matched) && !visit(candidate)) return false;
        }
        return true;
    }

    private async IAsyncEnumerable<IReadOnlyList<OfferItemScopeRow>> ActiveOfferPagesAsync(
        OfferItemScopeFilter filter, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        int? total = null;
        for (var page = 1; page <= 100000; page++)
        {
            var result = await offers.QueryActiveAsync(filter, page, MatchedPageSize, token);
            total ??= result.Counts.OfferCount;
            var expected = Math.Max(0, Math.Min(MatchedPageSize, total.Value - (page - 1) * MatchedPageSize));
            if (result.Counts.OfferCount != total.Value || result.Rows.Count != expected
                || result.Rows.Select(x => x.OfferId).Distinct().Count() != result.Rows.Count) Invalid();
            if (result.Rows.Count == 0) yield break;
            yield return result.Rows;
            if ((long)page * MatchedPageSize >= total.Value) yield break;
        }
        Invalid();
    }

    /// <summary>Current seller-relevance projection over an exact, bounded authored page.
    /// The authored scope remains the consent record; this projection is not historical inventory.</summary>
    public async Task<IReadOnlyList<Guid>?> ReadSellerRelevantScopeMembersAsync(Guid sellerId, string? market,
        string currency, string kind, IReadOnlyList<Guid> ids, CancellationToken token)
    {
        var ctx = Context(currency);
        if (sellerId == Guid.Empty || market is null || !string.Equals(market, ctx.Market, StringComparison.Ordinal)
            || ids.Count > MatchedPageSize || ids.Any(x => x == Guid.Empty)) Invalid();
        if (ids.Count == 0) return [];
        if (kind == "seller_party_id") return ids.Where(x => x == sellerId).ToArray();
        if (kind is not ("offer_id" or "product_id" or "variant_id" or "brand_id" or "category_id")) Invalid();
        var requested = ids.ToHashSet();
        var matched = new HashSet<Guid>();
        var filter = new OfferItemScopeFilter(SellerIds: [sellerId], Channel: ctx.Channel,
            OfferIds: kind == "offer_id" ? requested : null, VariantIds: kind == "variant_id" ? requested : null);
        await foreach (var rows in ActiveOfferPagesAsync(filter, token))
        {
            var eligible = await prices.GetEligiblePricesAsync(rows.Select(x => x.OfferId).ToArray(),
                BasePriceFilter(ctx), token);
            var active = rows.Where(x => x.SellerPartyId == sellerId && eligible.ContainsKey(x.OfferId)).ToArray();
            if (active.Length == 0) continue;
            var facts = (await catalog.GetVariantFactsAsync(active.Select(x => x.CatalogVariantId).Distinct().ToArray(),
                "fa-IR", token)).ToDictionary(x => x.VariantId);
            foreach (var row in active)
            {
                if (!facts.TryGetValue(row.CatalogVariantId, out var fact)) continue;
                IEnumerable<Guid> references = kind switch
                {
                    "offer_id" => [row.OfferId],
                    "variant_id" => [row.CatalogVariantId],
                    "product_id" => [fact.ProductId],
                    "brand_id" => fact.BrandId is { } brand ? [brand] : [],
                    "category_id" => fact.CategoryIds,
                    _ => [],
                };
                matched.UnionWith(references.Where(requested.Contains));
            }
            if (matched.Count == requested.Count) break;
        }
        return ids.Where(matched.Contains).ToArray();
    }

    private sealed record CandidateScope(
        ScopeContext Ctx, Guid? OwnerSellerId, IReadOnlyList<Guid> PriceEligibleOfferIds,
        OfferItemScopeFilter OfferBaseFilter, IReadOnlyCollection<Guid> AllowedVariantIds, IReadOnlyCollection<Guid> AllowedProductIds);

    private async Task<CandidateScope> CandidateScopeAsync(Guid? ownerSellerId, string currency, CancellationToken token)
    {
        var ctx = Context(currency);
        var priceEligible = await prices.ListEligibleOfferIdsAsync(BasePriceFilter(ctx), token);
        var rawBase = SeedOfferFilter(ownerSellerId, ctx, priceEligible);
        var rawVariants = await offers.ListDistinctVariantIdsAsync(rawBase, token);
        var variantIds = await catalog.ResolveExistingVariantIdsAsync(rawVariants, token);
        var offerBase = rawBase with { VariantIds = variantIds };
        var facts = await catalog.GetVariantFactsAsync(variantIds, "fa-IR", token);
        var productIds = facts.Select(x => x.ProductId).Distinct().Where(id => id != Guid.Empty).ToArray();
        return new CandidateScope(ctx, ownerSellerId, priceEligible, offerBase, variantIds, productIds);
    }

    private static void ValidateSelectionQuery(IReadOnlyList<string> searchTerms, int page, int pageSize)
    {
        if (page < 1 || page > 100000 || pageSize < 1 || pageSize > 20 || searchTerms.Count > 5
            || searchTerms.Any(t => t.Length > 64)) Invalid();
    }

    private async Task<OfferItemScopeFilter> OfferCandidateFilterAsync(CandidateScope scope, IReadOnlyList<string> searchTerms, CancellationToken token)
    {
        var clean = searchTerms.Select(t => t.Trim()).Where(t => t.Length > 0).ToArray();
        if (clean.Length == 0) return scope.OfferBaseFilter;
        var (variantIds, sellerIds) = await SearchIdsAsync(clean, token);
        return scope.OfferBaseFilter with { SearchTerms = clean, SearchVariantIds = variantIds, SearchSellerIds = sellerIds };
    }

    public async Task<PromotionItemScopeSelectionCandidatePage> QuerySelectionCandidatesAsync(
        Guid? ownerSellerId, string currency, string kind, IReadOnlyList<string> searchTerms, int page, int pageSize, string locale, CancellationToken token)
    {
        ValidateSelectionQuery(searchTerms, page, pageSize);
        var clean = searchTerms.Select(t => t.Trim()).Where(t => t.Length > 0).ToArray();
        var scope = await CandidateScopeAsync(ownerSellerId, currency, token);
        var language = string.IsNullOrWhiteSpace(locale) ? "fa-IR" : locale.Trim();
        if (kind == "offer")
        {
            var filter = await OfferCandidateFilterAsync(scope, clean, token);
            var result = await offers.QueryActiveAsync(filter, page, pageSize, token);
            var fingerprint = Hash("offer|" + NormTerms(clean) + "|" + result.Counts.OfferCount + "|" + scope.Ctx.Currency + "|" + (ownerSellerId?.ToString() ?? "-"));
            return new PromotionItemScopeSelectionCandidatePage(result.Rows.Select(x => x.OfferId).ToArray(), result.Counts.OfferCount, fingerprint);
        }
        if (kind == "product")
        {
            var pageResult = await catalog.QueryProductCandidatesAsync(clean, scope.AllowedProductIds, page, pageSize, language, token);
            return new PromotionItemScopeSelectionCandidatePage(pageResult.Ids, pageResult.TotalCount, pageResult.Fingerprint);
        }
        if (kind == "variant")
        {
            var pageResult = await catalog.QueryVariantCandidatesAsync(clean, scope.AllowedVariantIds, page, pageSize, language, token);
            return new PromotionItemScopeSelectionCandidatePage(pageResult.Ids, pageResult.TotalCount, pageResult.Fingerprint);
        }
        Invalid();
        return null!;
    }

    public async Task<PromotionItemScopeSelectionMatching> PreviewSelectionMatchingAsync(
        Guid? ownerSellerId, string currency, string kind, IReadOnlyList<string> searchTerms, CancellationToken token)
    {
        ValidateSelectionQuery(searchTerms, 1, 20);
        var clean = searchTerms.Select(t => t.Trim()).Where(t => t.Length > 0).ToArray();
        var scope = await CandidateScopeAsync(ownerSellerId, currency, token);
        if (kind == "offer")
        {
            var filter = await OfferCandidateFilterAsync(scope, clean, token);
            var counts = await offers.CountActiveAsync(filter, token);
            var fingerprint = Hash("offer|" + NormTerms(clean) + "|" + counts.OfferCount + "|" + scope.Ctx.Currency + "|" + (ownerSellerId?.ToString() ?? "-"));
            return new PromotionItemScopeSelectionMatching(counts.OfferCount, fingerprint);
        }
        if (kind == "product")
        {
            var pageResult = await catalog.QueryProductCandidatesAsync(clean, scope.AllowedProductIds, 1, 20, "fa-IR", token);
            return new PromotionItemScopeSelectionMatching(pageResult.TotalCount, pageResult.Fingerprint);
        }
        if (kind == "variant")
        {
            var pageResult = await catalog.QueryVariantCandidatesAsync(clean, scope.AllowedVariantIds, 1, 20, "fa-IR", token);
            return new PromotionItemScopeSelectionMatching(pageResult.TotalCount, pageResult.Fingerprint);
        }
        Invalid();
        return null!;
    }

    public async Task<IReadOnlyList<Guid>> ListAllSelectionCandidateIdsAsync(
        Guid? ownerSellerId, string currency, string kind, IReadOnlyList<string> searchTerms, CancellationToken token)
    {
        ValidateSelectionQuery(searchTerms, 1, 20);
        var clean = searchTerms.Select(t => t.Trim()).Where(t => t.Length > 0).ToArray();
        var scope = await CandidateScopeAsync(ownerSellerId, currency, token);
        if (kind == "offer")
        {
            var filter = await OfferCandidateFilterAsync(scope, clean, token);
            return await offers.ListOfferIdsAsync(filter, null, token);
        }
        if (kind == "product") return await catalog.ListProductCandidateIdsAsync(clean, scope.AllowedProductIds, token);
        if (kind == "variant") return await catalog.ListVariantCandidateIdsAsync(clean, scope.AllowedVariantIds, token);
        Invalid();
        return [];
    }

    public async Task<IReadOnlyList<Guid>> FilterExistingCandidateIdsAsync(
        Guid? ownerSellerId, string currency, string kind, IReadOnlyCollection<Guid> ids, CancellationToken token)
    {
        var distinct = ids.Distinct().ToArray();
        if (distinct.Length == 0) return [];
        if (kind == "product") return await catalog.ResolveExistingProductIdsAsync(distinct, token);
        if (kind == "variant") return await catalog.ResolveExistingVariantIdsAsync(distinct, token);
        if (kind != "offer") { Invalid(); return []; }
        var scope = await CandidateScopeAsync(ownerSellerId, currency, token);
        var eligibleSet = scope.PriceEligibleOfferIds.ToHashSet();
        var candidate = distinct.Where(eligibleSet.Contains).ToArray();
        if (candidate.Length == 0) return [];
        var active = await offers.ListOfferIdsAsync(scope.OfferBaseFilter with { OfferIds = candidate }, null, token);
        return active;
    }

    public async Task<IReadOnlyList<Guid>> SearchSelectedIdsAsync(
        Guid? ownerSellerId, string currency, string kind, IReadOnlyList<string> searchTerms, CancellationToken token)
    {
        ValidateSelectionQuery(searchTerms, 1, 20);
        var clean = searchTerms.Select(t => t.Trim()).Where(t => t.Length > 0).ToArray();
        if (clean.Length == 0) return [];
        var scope = await CandidateScopeAsync(ownerSellerId, currency, token);
        if (kind == "offer")
        {
            var filter = await OfferCandidateFilterAsync(scope, clean, token);
            return await offers.ListOfferIdsAsync(filter, null, token);
        }
        if (kind == "product") return await catalog.ListProductCandidateIdsAsync(clean, scope.AllowedProductIds, token);
        if (kind == "variant") return await catalog.ListVariantCandidateIdsAsync(clean, scope.AllowedVariantIds, token);
        Invalid();
        return [];
    }
}
