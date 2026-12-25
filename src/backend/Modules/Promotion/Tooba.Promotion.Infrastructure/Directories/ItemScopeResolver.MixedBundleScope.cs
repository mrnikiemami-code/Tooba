using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class ItemScopeResolver
{
    // Read-only display projection of the same authorized direct Items union. The owning save
    // independently re-proves the persisted tree; this result never authorizes a write.
    private async Task<MatchedOutcome> BuildMixedBundleOutcomeAsync(Guid? ownerSellerId, ScopeContext ctx,
        PromotionItemScopeSpec scope, string locale, CancellationToken token)
    {
        MatchedOutcome Rejected() => new("invalid", ["scope-invalid-reference"], Hash("bundle-scope-invalid"),
            0, 0, 0, [], [], ScopeOutcomeKind.Filter, null, null, null);
        if (scope.Mode != "direct" || scope.Dynamic is not null || scope.Direct is not { } direct
            || direct.BundleRevisions is not { Count: >= 1 and <= CampaignScopedPriceMatrix.MaximumOffers } keys
            || currencies is null || ownerSellerId == Guid.Empty) return Rejected();

        var currency = (await currencies.ListActiveAsync(token)).Where(x => x.Code == ctx.Currency).ToArray();
        if (currency.Length != 1 || currency[0].DecimalPlaces is < 0 or > 4) return Rejected();
        var facts = await ReadExactBundlePriceFactsAsync(ownerSellerId, ctx, currency[0].DecimalPlaces, keys, token);
        if (facts is null || facts.Count != keys.Count) return Rejected();

        var ordinary = direct with { BundleRevisions = null };
        var hasOrdinary = (ordinary.OfferIds?.Count ?? 0) + (ordinary.ProductIds?.Count ?? 0)
            + (ordinary.VariantIds?.Count ?? 0) > 0 || ordinary.OfferSet is not null
            || ordinary.ProductSet is not null || ordinary.VariantSet is not null;
        var outcome = hasOrdinary ? await BuildDirectOutcomeAsync(ownerSellerId, ctx, ordinary, locale, token)
            : await EmptyValidAsync("direct", "bundle-only", ctx);
        if (outcome.Status != "valid") return outcome;
        if (outcome.OfferCount > CampaignScopedPriceMatrix.MaximumOffers - facts.Count) return Rejected();

        // At most 60 targets; obtain every exact seller, not the legacy 20-seller display prefix.
        IReadOnlyList<Guid> ordinarySellers = outcome.Rows is { } rows
            ? rows.Select(x => x.SellerPartyId).Distinct().ToArray()
            : outcome.OfferCount > 0 && outcome.Filter is { } filter
                ? await offers.ListAllDistinctSellerIdsAsync(filter, token) : [];
        if (ordinarySellers.Distinct().Count() != outcome.SellerCount || ordinarySellers.Contains(Guid.Empty)) return Rejected();
        var sellers = ordinarySellers.Concat(facts.Select(x => x.SellerId)).Distinct().OrderBy(x => x).ToArray();
        var bundleRows = facts.Select(x => new PromotionItemScopeBundlePrice(x.Key.BundleId, x.Key.BundleRevision,
            x.SellerId, x.BasePriceMinor, x.Currency, x.PriceId, x.CompositionFingerprint)).ToArray();
        var material = string.Join('|', bundleRows.Select(x => FormattableString.Invariant(
            $"{x.BundleId:D}:{x.BundleRevision}:{x.SellerId:D}:{x.PriceId:D}:{x.BasePriceMinor}:{x.CompositionFingerprint}")));
        return outcome with
        {
            SellerCount = sellers.Length,
            SellerIds = sellers,
            Fingerprint = Hash(outcome.Fingerprint + "|bundles|" + material),
            BundlePrices = bundleRows
        };
    }
}
