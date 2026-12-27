using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Cart.Contracts.Errors;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Read-only application adapter. Scope, identity and amounts must come from owner contracts.
internal sealed class CampaignCartEligibilityReader(ICartEligibilitySnapshotReader carts,
    CampaignPurchaseFactReader purchases, CampaignEligibilitySnapshotReader snapshots,
    ICurrentCommerceContext commerce, ICurrentStoreCommerceContext storeCommerce, IClock clock)
    : ICampaignCartEligibilityReader
{
    public async Task<CampaignCartEligibilityPreview> ReadAsync(Guid cartId, Guid? authenticatedUserId,
        string? guestSecret, CancellationToken token)
    {
        var context = EligibilityCommerceScope.Require(commerce);
        var store = storeCommerce.Current ?? throw new InvalidOperationException("Store commerce is unresolved.");
        var access = new CartAccess(authenticatedUserId, guestSecret);
        var cart = await carts.ReadAsync(cartId, access, token)
            ?? throw new SemanticException(new SemanticError(CartErrorCodes.Missing));
        if (cart.CartId != cartId || cart.CustomerUserId == Guid.Empty
            || cart.CustomerUserId is { } owner && owner != authenticatedUserId)
            throw new SemanticException(new SemanticError(CartErrorCodes.AccessDenied));
        if (!string.Equals(cart.Channel.ToString(), store.SalesChannel?.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new SemanticException(new SemanticError(CartErrorCodes.CommerceChannelUnconfigured));

        var partitions = Partition(cart);
        var now = clock.UtcNow;
        var results = new List<CampaignCartEligibilityDecision>();
        foreach (var (currency, lines) in partitions)
        {
            var resolved = await purchases.ReadAsync(lines, cart.Market, currency, token, now);
            if (resolved.Channel != cart.Channel)
                throw new SemanticException(new SemanticError(CartErrorCodes.CommerceChannelUnconfigured));
            var facts = CreateFacts(resolved.Market, resolved.Currency, true, resolved.Lines);
            var evaluated = await snapshots.DiscoverAndReadBatchAsync(
                [new(cart.CartId, facts, cart.CartId, cart.Version)], resolved.Channel.ToString(),
                cart.CustomerUserId, token, now);
            results.AddRange(evaluated.Select(x => Map(currency, x)));
        }

        // Reread from Cart without re-quoting; no positive result survives a change of cart or owner.
        var current = await carts.ReadAsync(cartId, access, token);
        if (!SameSnapshot(cart, current))
            throw new SemanticException(new SemanticError(CartErrorCodes.VersionConflict));
        if (!ReferenceEquals(context, commerce.Current) || !ReferenceEquals(store, storeCommerce.Current))
            throw new InvalidOperationException("Commerce context changed during cart evaluation.");
        return new(cartId, cart.Version, now, cart.Market, cart.Channel.ToString(), results.ToArray());
    }

    public async Task<CampaignCardEligibilityPreview> ReadCardsAsync(IReadOnlyList<Guid> offerIds,
        Guid? authenticatedUserId, CancellationToken token)
    {
        var context = EligibilityCommerceScope.Require(commerce);
        var store = storeCommerce.Current ?? throw new InvalidOperationException("Store commerce is unresolved.");
        if (authenticatedUserId == Guid.Empty) throw new ArgumentException("Invalid buyer identity.");
        var now = clock.UtcNow;
        var resolved = await purchases.ReadCardsAsync(offerIds, token, now);
        var contexts = resolved.Lines.Select(line => new EligibilityContext(line.LineId,
            CreateFacts(resolved.Market, resolved.Currency, false, [line]))).ToArray();
        var evaluated = await snapshots.DiscoverAndReadBatchAsync(contexts, resolved.Channel.ToString(),
            authenticatedUserId, token, now);
        var available = resolved.Lines.Select(x => x.LineId).ToHashSet();
        var byCard = evaluated.ToLookup(x => x.ContextId);
        var cards = offerIds.Select(id => new CampaignCardEligibility(id, available.Contains(id) ? null : "OFFER_UNAVAILABLE",
            byCard[id].Select(x => Map(resolved.Currency, x)).ToArray())).ToArray();
        if (!ReferenceEquals(context, commerce.Current) || !ReferenceEquals(store, storeCommerce.Current))
            throw new InvalidOperationException("Commerce context changed during card evaluation.");
        return new(resolved.Market, resolved.Currency, resolved.Channel.ToString(), now, cards);
    }

    private static EligibilityFacts CreateFacts(string market, string currency, bool hasCart,
        IReadOnlyList<EligibilityPurchase> lines) =>
        new(market, currency, null, hasCart, lines,
            new Dictionary<Guid, IReadOnlySet<Guid>>(), new Dictionary<Guid, PromotionProductQuantityOperands>(),
            new Dictionary<Guid, EligibilityHistory>(), new Dictionary<Guid, IReadOnlySet<string>>(), null);

    private static CampaignCartEligibilityDecision Map(string currency, EligibilityDecision x) =>
        new(currency, x.CampaignId, x.RevisionId, x.CampaignRevision, x.PromotionId, x.VersionId,
            x.RuleVersion, x.TermsFingerprint, x.Eligible, x.Reason, x.Lines,
            x.Purchases.Select(p => new CampaignEligiblePurchase(p.LineId, p.SellerId, p.OfferId, p.VariantId,
                p.ProductId, p.Bundle?.BundleId, p.Bundle?.BundleRevision, p.Quantity, p.SalePrice,
                p.MerchandiseAmount, p.PriceId, p.MerchandisingCampaignId, p.UnitGrams)).ToArray(),
            x.Quantities.Select(q => new CampaignEligibilityQuantity(q.NodeId, q.Fact, q.ProductId, q.Actual,
                q.Required, q.Upper, q.Passed)).ToArray(), x.SourceVersions);

    internal static IReadOnlyDictionary<string, IReadOnlyList<AuthorizedOfferPurchase>> Partition(CartEligibilitySnapshot cart)
    {
        if (cart.Lines.Select(x => x.LineId).Distinct().Count() != cart.Lines.Count)
            throw new SemanticException(new SemanticError(CartErrorCodes.Rejected));
        if (cart.Lines.Any(x => x.Currency is not { Length: 3 } || x.Currency.Any(c => c is < 'A' or > 'Z')))
            throw new SemanticException(new SemanticError(CartErrorCodes.LineCurrencyMissing));
        return cart.Lines.GroupBy(x => x.Currency!, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<AuthorizedOfferPurchase>)g.Select(x =>
                new AuthorizedOfferPurchase(x.LineId, x.OfferId, x.SellerId, x.VariantId, x.Quantity,
                    g.Key, x.MerchandisingCampaignId)).ToArray(), StringComparer.Ordinal);
    }

    internal static bool SameSnapshot(CartEligibilitySnapshot before, CartEligibilitySnapshot? after) =>
        after is not null && before.CartId == after.CartId && before.Version == after.Version
        && before.CustomerUserId == after.CustomerUserId && before.Market == after.Market
        && before.Channel == after.Channel && before.Lines.SequenceEqual(after.Lines);
}
