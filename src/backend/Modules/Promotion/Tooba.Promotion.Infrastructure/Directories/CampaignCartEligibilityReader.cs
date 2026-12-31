using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Cart.Contracts.Errors;
using Tooba.Order.Contracts.Shipping;
using Tooba.Payment.Contracts.Ports;
using System.Globalization;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed record AuthorizedPurchasePartition(IReadOnlyList<AuthorizedOfferPurchase> Offers,
    IReadOnlyList<CartEligibilityBundleLine> Bundles);

// Request-local state, never cached or returned outside the protected internal pipeline.
internal sealed record PreparedCartEligibility(CommerceContext Context, StoreCommerceContext Store, CartAccess Access,
    CartEligibilitySnapshot Cart, DateTimeOffset At, IReadOnlyList<EligibilityPreparedBatch> Batches,
    IReadOnlyDictionary<string, IReadOnlyList<EligibilityPurchase>>? PaidPurchases = null,
    bool RewardResourceLimited = false, CampaignRewardOwnerReadIndex? OwnerRead = null,
    bool CompositionLinesComplete = true, CampaignCompositionSelections? CompositionSelections = null,
    bool CompositionSelectionUnproved = false)
{
    // Request-local access proof contains the guest secret; do not render it in diagnostics.
    public override string ToString() => nameof(PreparedCartEligibility);
}

internal sealed record FinalizedCompositionCart(CampaignCartEligibilityPreview Preview,
    CampaignCompositionEvidence? Evidence, bool ResourceLimited = false);

// Read-only application adapter. Scope, identity and amounts must come from owner contracts.
internal sealed class CampaignCartEligibilityReader(ICartEligibilitySnapshotReader carts,
    CampaignPurchaseFactReader purchases, CampaignBundlePurchaseFactReader bundlePurchases,
    CampaignEligibilitySnapshotReader snapshots,
    ICurrentCommerceContext commerce, ICurrentStoreCommerceContext storeCommerce, IClock clock,
    IPromotionShippingSelectionReader? shipping = null, IPromotionPaymentMethodSelectionReader? payment = null,
    CampaignRewardEvaluationSettings? rewardSettings = null)
    : ICampaignCartEligibilityReader, ICampaignCardAssessmentReader
{
    public async Task<CampaignCartEligibilityPreview> ReadAsync(Guid cartId, Guid? authenticatedUserId,
        string? guestSecret, CancellationToken token, CampaignSelectedPaymentMethod? selectedPayment = null)
    {
        var prepared = await PrepareCartAsync(cartId, authenticatedUserId, guestSecret, token, selectedPayment);
        return await FinalizeCartAsync(prepared, token);
    }

    internal async Task<PreparedCartEligibility> PrepareCartAsync(Guid cartId, Guid? authenticatedUserId,
        string? guestSecret, CancellationToken token, CampaignSelectedPaymentMethod? selectedPayment, CampaignRewardWorkBudget? rewardBudget = null,
        Guid? rewardTargetRevision = null, bool authorizeOnly = false, int? expectedCartVersion = null,
        long? shippingSelectionRevision = null)
    {
        var context = EligibilityCommerceScope.Require(commerce);
        var store = storeCommerce.Current ?? throw new InvalidOperationException(EligibilityInvariantDiagnostics.CartCommerceUnresolved);
        RequireScope(context, store, token);
        if (cartId == Guid.Empty || authenticatedUserId == Guid.Empty || guestSecret is { Length: > 256 })
            throw new SemanticException(new SemanticError(CartErrorCodes.Rejected));
        var access = new CartAccess(authenticatedUserId, guestSecret);
        var cart = await carts.ReadAsync(cartId, access, token)
            ?? throw new SemanticException(new SemanticError(CartErrorCodes.Missing));
        RequireScope(context, store, token);
        if (cart.CartId != cartId || cart.CustomerUserId == Guid.Empty
            || cart.CustomerUserId is { } owner && owner != authenticatedUserId)
            throw new SemanticException(new SemanticError(CartErrorCodes.AccessDenied));
        if (!string.Equals(cart.Channel.ToString(), store.SalesChannel?.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new SemanticException(new SemanticError(CartErrorCodes.CommerceChannelUnconfigured));

        var now = clock.UtcNow;
        if (authorizeOnly || expectedCartVersion is int version && cart.Version != version)
            return new(context, store, access, cart, now, []);
        try
        {
            // Authorization has already succeeded. Bound work before partitioning and calling
            // Catalog/Pricing/Inventory; a limited request never returns partial S12 candidates.
            rewardBudget?.ChargeWork((long)(cart.Lines?.Count ?? 0) + (cart.BundleLines?.Count ?? 0));
            var partitions = Partition(cart);
            rewardBudget?.ChargeWork(partitions.Count);
            if (selectedPayment is not null && (selectedPayment.CartId != cart.CartId || selectedPayment.CartVersion != cart.Version
                || selectedPayment.MethodId == Guid.Empty || selectedPayment.Currency is null
                || !partitions.ContainsKey(selectedPayment.Currency)))
                throw new SemanticException(new SemanticError(CartErrorCodes.VersionConflict));
            var authorizedLines = cart.Lines.Select(l => (l.LineId, l.SellerId, Currency: l.Currency!))
                .Concat(cart.BundleLines.Select(l => (l.LineId, l.SellerId, Currency: l.Currency!)))
                .ToDictionary(l => l.LineId, l => (l.SellerId, l.Currency));
            CampaignCompositionSelections? compositionSelections = null;
            if (expectedCartVersion.HasValue)
            {
                compositionSelections = await CampaignCompositionSelectionReader.ReadAsync(cart.CartId, cart.Version,
                    authorizedLines, selectedPayment, shippingSelectionRevision, shipping, payment,
                    rewardBudget ?? throw new InvalidOperationException("promotion.composition.budget_missing"),
                    () => RequireScope(context, store, token), token);
                RequireScope(context, store, token);
                if (compositionSelections is null)
                    return new(context, store, access, cart, now, [], CompositionSelectionUnproved: true);
            }
            var ownerRead = rewardBudget is null ? null : bundlePurchases.OpenRewardOwnerRead(cart.Channel);
            var prepared = new List<EligibilityPreparedBatch>();
            var paid = new Dictionary<string, IReadOnlyList<EligibilityPurchase>>(StringComparer.Ordinal);
            bool compositionLinesComplete = true;
            foreach (var (currency, lines) in partitions)
            {
                RequireScope(context, store, token);
                var resolved = await purchases.ReadAsync(lines.Offers, cart.Market, currency, token, now, ownerRead);
                RequireScope(context, store, token);
                if (resolved.Channel != cart.Channel)
                    throw new SemanticException(new SemanticError(CartErrorCodes.CommerceChannelUnconfigured));
                var bundles = lines.Bundles.Count == 0 ? Array.Empty<EligibilityPurchase>()
                    : await bundlePurchases.ReadAsync(lines.Bundles, resolved.Market, resolved.Currency, resolved.Channel, now, token, ownerRead);
                RequireScope(context, store, token);
                EligibilityPurchase[] partitionPurchases = [.. resolved.Lines, .. bundles];
                paid.Add(currency, partitionPurchases);
                if (expectedCartVersion.HasValue)
                {
                    // A missing or foreign owner line cannot turn a potentially eligible cart into NoEligible.
                    var lineIds = partitionPurchases.Select(p => p.LineId).ToHashSet();
                    var expectedIds = lines.Offers.Select(p => p.LineId).Concat(lines.Bundles.Select(p => p.LineId)).ToHashSet();
                    compositionLinesComplete &= lineIds.Count == partitionPurchases.Length && lineIds.SetEquals(expectedIds)
                        && partitionPurchases.All(p => authorizedLines.TryGetValue(p.LineId, out var owner)
                            && owner.SellerId == p.SellerId && owner.Currency == currency);
                }
                var facts = CreateFacts(resolved.Market, resolved.Currency, true, partitionPurchases);
                var batch = await snapshots.PrepareDiscoveryBatchAsync(
                    [new(cart.CartId, facts, cart.CartId, cart.Version,
                        new(authorizedLines, selectedPayment is { } choice && choice.Currency == currency ? choice.MethodId : null,
                            compositionSelections))], resolved.Channel.ToString(),
                    cart.CustomerUserId, token, now, rewardBudget, rewardTargetRevision, expectedCartVersion.HasValue);
                RequireScope(context, store, token);
                if (batch is not null) prepared.Add(batch);
            }

            RequireScope(context, store, token);
            return new(context, store, access, cart, now, prepared, paid, OwnerRead: ownerRead,
                CompositionLinesComplete: compositionLinesComplete, CompositionSelections: compositionSelections);
        }
        catch (CampaignRewardResourceLimitException) when (rewardBudget is not null)
        {
            RequireScope(context, store, token);
            return new(context, store, access, cart, now, [], RewardResourceLimited: true);
        }
    }

    private void RequireScope(CommerceContext context, StoreCommerceContext store, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!ReferenceEquals(context, EligibilityCommerceScope.Require(commerce))
            || !ReferenceEquals(store, storeCommerce.Current))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.CartCommerceChangedEvaluation);
    }

    internal void RequirePreparedScope(PreparedCartEligibility prepared, CancellationToken token) =>
        RequireScope(prepared.Context, prepared.Store, token);

    // Called once, after all reward/fact work for every currency. S12 still uses this exact path.
    internal async Task<CampaignCartEligibilityPreview> FinalizeCartAsync(PreparedCartEligibility prepared,
        CancellationToken token, IReadOnlyDictionary<Guid, string>? rewardHashes = null,
        Func<CancellationToken, Task>? verifyPromotionOwnerFacts = null) =>
        (await FinalizeCoreAsync(prepared, token, rewardHashes, verifyPromotionOwnerFacts, null)).Preview;

    internal Task<FinalizedCompositionCart> FinalizeCompositionCartAsync(PreparedCartEligibility prepared,
        CancellationToken token, IReadOnlyDictionary<Guid, string> rewardHashes,
        Func<CancellationToken, Task>? verifyPromotionOwnerFacts, CampaignRewardWorkBudget budget) =>
        FinalizeCoreAsync(prepared, token, rewardHashes, verifyPromotionOwnerFacts, budget);

    private async Task<FinalizedCompositionCart> FinalizeCoreAsync(PreparedCartEligibility prepared,
        CancellationToken token, IReadOnlyDictionary<Guid, string>? rewardHashes,
        Func<CancellationToken, Task>? verifyPromotionOwnerFacts, CampaignRewardWorkBudget? compositionBudget)
    {
        RequirePreparedScope(prepared, token);
        var cart = prepared.Cart;
        var current = await carts.ReadAsync(cart.CartId, prepared.Access, token);
        RequirePreparedScope(prepared, token);
        if (!SameSnapshot(cart, current))
            throw new SemanticException(new SemanticError(CartErrorCodes.VersionConflict));
        await VerifySelectionsAsync(prepared, token);
        RequirePreparedScope(prepared, token);
        CampaignCartEligibilityPreview Preview(IReadOnlyList<CampaignCartEligibilityDecision> decisions) =>
            new(cart.CartId, cart.Version, prepared.At, cart.Market, cart.Channel.ToString(), decisions);
        try
        {
            var verified = await snapshots.VerifyPreparedBatchesAsync(prepared.Batches, token, rewardHashes,
                verifyPromotionOwnerFacts, compositionBudget);
            RequirePreparedScope(prepared, token);
            CampaignCompositionEvidence? evidence = null;
            if (compositionBudget is not null)
            {
                var currencies = prepared.PaidPurchases?.Keys.Order(StringComparer.Ordinal).ToArray() ?? [];
                bool marketplace = prepared.Context.Edition.Edition == ToobaEdition.Marketplace;
                // Every currency partition, including no-match partitions, is accounted for before proof is consumable.
                bool complete = prepared.CompositionLinesComplete && prepared.PaidPurchases is not null
                    && prepared.CompositionSelections is not null
                    && verified.Count == currencies.Length
                    && verified.Select(b => b.Currency).ToHashSet(StringComparer.Ordinal).SetEquals(currencies)
                    && verified.All(b => b.Composition is { Complete: true } c && c.Marketplace == marketplace
                        && c.Currencies.Count == 1 && c.Currencies[0] == b.Currency);
                compositionBudget.ChargeWork(verified.Sum(b => (long)b.Decisions.Count
                    + (b.Composition?.Revisions.Count ?? 0) + (b.Composition?.SellingConsents.Count ?? 0)));
                evidence = new(complete, marketplace, currencies,
                    verified.SelectMany(b => b.Composition?.Revisions ?? []).ToArray(),
                    verified.SelectMany(b => b.Composition?.SellingConsents ?? []).ToArray(),
                    prepared.CompositionSelections?.Evidence);
            }
            return new(Preview(verified.SelectMany(b => b.Decisions.Select(x => Map(b.Currency, x))).ToArray()), evidence);
        }
        catch (CampaignRewardResourceLimitException) when (compositionBudget is not null)
        {
            RequirePreparedScope(prepared, token);
            return new(Preview([]), null, ResourceLimited: true);
        }
    }

    // A selection can change without changing Cart.Version. Reread only owner facts actually consumed.
    private async Task VerifySelectionsAsync(PreparedCartEligibility prepared, CancellationToken token)
    {
        RequirePreparedScope(prepared, token);
        var cart = prepared.Cart;
        var stamps = prepared.Batches.SelectMany(b => b.Decisions).SelectMany(d => d.SourceVersions).ToArray();
        var shippingStamps = stamps.Where(s => s.Authority == CampaignSelectionFactSource.ShippingAuthority).ToArray();
        var paymentStamps = stamps.Where(s => s.Authority == CampaignSelectionFactSource.PaymentAuthority).ToArray();
        try
        {
            if (prepared.CompositionSelections is { } selection)
            {
                var evidence = selection.Evidence;
                if (evidence.CartId != cart.CartId || evidence.CartVersion != cart.Version
                    || shippingStamps.Any(s => evidence.ShippingSelectionRevision is not long revision
                        || s.Reference != cart.CartId.ToString("D") || s.Version != revision.ToString(CultureInfo.InvariantCulture))
                    || paymentStamps.Any(s => evidence.Payment is null || s.Reference != evidence.Payment.MethodId.ToString("D"))
                    || !await CampaignCompositionSelectionReader.VerifyAsync(evidence, shipping, payment,
                        () => RequirePreparedScope(prepared, token), token))
                    throw new SemanticException(new SemanticError(CartErrorCodes.VersionConflict));
                RequirePreparedScope(prepared, token);
                return;
            }
            if (shippingStamps.Length > 0)
            {
                RequirePreparedScope(prepared, token);
                var revision = shipping is null ? null : await shipping.ReadRevisionAsync(new(cart.CartId, cart.Version), token);
                RequirePreparedScope(prepared, token);
                if (revision is null || shippingStamps.Any(s => s.Reference != cart.CartId.ToString("D")
                    || s.Version != revision.Value.ToString(CultureInfo.InvariantCulture)))
                    throw new SemanticException(new SemanticError(CartErrorCodes.VersionConflict));
            }
            if (paymentStamps.Length > 0)
            {
                RequirePreparedScope(prepared, token);
                var methods = paymentStamps.Select(s => Guid.TryParseExact(s.Reference, "D", out var id) ? id : Guid.Empty)
                    .Distinct().ToArray();
                if (payment is null || methods.Contains(Guid.Empty)
                    || !(await payment.ResolveSelectableAsync(methods, token)).ToHashSet().SetEquals(methods))
                    throw new SemanticException(new SemanticError(CartErrorCodes.VersionConflict));
                RequirePreparedScope(prepared, token);
            }
        }
        catch (Exception ex) when (!token.IsCancellationRequested && CampaignSelectionFactSource.Unavailable(ex))
        {
            throw new SemanticException(new SemanticError(CartErrorCodes.VersionConflict));
        }
    }

    public Task<CampaignCardEligibilityPreview> ReadCardsAsync(IReadOnlyList<Guid> offerIds,
        Guid? authenticatedUserId, CancellationToken token) =>
        ReadCardsCoreAsync(offerIds, authenticatedUserId, token, null);

    public async Task<CampaignCardAssessmentRead> ReadForAssessmentAsync(IReadOnlyList<Guid> offerIds,
        Guid? authenticatedUserId, CancellationToken token)
    {
        var context = EligibilityCommerceScope.Require(commerce);
        var store = storeCommerce.Current ?? throw new InvalidOperationException(EligibilityInvariantDiagnostics.CartCommerceUnresolved);
        var budget = new CampaignRewardWorkBudget(rewardSettings
            ?? throw new InvalidOperationException("promotion.reward.resource_settings_unresolved"));
        RequireScope(context, store, token);
        try
        {
            budget.ChargeWork(offerIds.Count);
            var preview = await ReadCardsCoreAsync(offerIds, authenticatedUserId, token, budget);
            RequireScope(context, store, token);
            return new(preview, false);
        }
        catch (CampaignRewardResourceLimitException)
        {
            RequireScope(context, store, token);
            return new(null, true);
        }
    }

    private async Task<CampaignCardEligibilityPreview> ReadCardsCoreAsync(IReadOnlyList<Guid> offerIds,
        Guid? authenticatedUserId, CancellationToken token, CampaignRewardWorkBudget? budget)
    {
        var context = EligibilityCommerceScope.Require(commerce);
        var store = storeCommerce.Current ?? throw new InvalidOperationException(EligibilityInvariantDiagnostics.CartCommerceUnresolved);
        if (authenticatedUserId == Guid.Empty) throw new ArgumentException("promotion.cart.buyer_invalid");
        var now = clock.UtcNow;
        RequireScope(context, store, token);
        var resolved = await purchases.ReadCardsAsync(offerIds, token, now);
        RequireScope(context, store, token);
        var contexts = resolved.Lines.Select(line => new EligibilityContext(line.LineId,
            CreateFacts(resolved.Market, resolved.Currency, false, [line]))).ToArray();
        var prepared = await snapshots.PrepareDiscoveryBatchAsync(contexts, resolved.Channel.ToString(),
            authenticatedUserId, token, now, budget);
        var evaluated = prepared is null ? Array.Empty<EligibilityDecision>()
            : (await snapshots.VerifyPreparedBatchesAsync([prepared], token, rewardBudget: budget))[0].Decisions;
        budget?.ChargeWork((long)evaluated.Count + offerIds.Count);
        var available = resolved.Lines.Select(x => x.LineId).ToHashSet();
        var byCard = evaluated.ToLookup(x => x.ContextId);
        var cards = offerIds.Select(id => new CampaignCardEligibility(id, available.Contains(id) ? null : "OFFER_UNAVAILABLE",
            byCard[id].Select(x => Map(resolved.Currency, x)).ToArray())).ToArray();
        RequireScope(context, store, token);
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
            x.Purchases.Select(MapPurchase).ToArray(),
            x.Quantities.Select(q => new CampaignEligibilityQuantity(q.NodeId, q.Fact, q.ProductId, q.Actual,
                q.Required, q.Upper, q.Passed)).ToArray(), x.SourceVersions);

    internal static CampaignEligiblePurchase MapPurchase(EligibilityPurchase p) =>
        new(p.LineId, p.SellerId, p.OfferId, p.VariantId, p.ProductId, p.Bundle?.BundleId,
            p.Bundle?.BundleRevision, p.Quantity, p.SalePrice, p.MerchandiseAmount, p.PriceId,
            p.MerchandisingCampaignId, p.UnitGrams, p.BundleCompositionFingerprint, p.PriceCurrencyScale);

    internal static IReadOnlyDictionary<string, AuthorizedPurchasePartition> Partition(CartEligibilitySnapshot cart)
    {
        if (cart.Lines is null || cart.BundleLines is null || cart.Lines.Any(x => x is null)
            || cart.BundleLines.Any(x => x is null))
            throw new SemanticException(new SemanticError(CartErrorCodes.Rejected));
        var ids = cart.Lines.Select(x => x.LineId).Concat(cart.BundleLines.Select(x => x.LineId)).ToArray();
        if (ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Length)
            throw new SemanticException(new SemanticError(CartErrorCodes.Rejected));
        var currencies = cart.Lines.Select(x => x.Currency).Concat(cart.BundleLines.Select(x => x.Currency)).ToArray();
        if (currencies.Any(x => x is not { Length: 3 } || x.Any(c => c is < 'A' or > 'Z')))
            throw new SemanticException(new SemanticError(CartErrorCodes.LineCurrencyMissing));

        var offers = cart.Lines.ToLookup(x => x.Currency!, StringComparer.Ordinal);
        var bundles = cart.BundleLines.ToLookup(x => x.Currency!, StringComparer.Ordinal);
        return currencies.Select(x => x!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .ToDictionary(currency => currency, currency => new AuthorizedPurchasePartition(
                offers[currency].Select(x => new AuthorizedOfferPurchase(x.LineId, x.OfferId, x.SellerId, x.VariantId,
                    x.Quantity, currency, x.MerchandisingCampaignId)).ToArray(), bundles[currency].ToArray()),
                StringComparer.Ordinal);
    }

    internal static bool SameSnapshot(CartEligibilitySnapshot before, CartEligibilitySnapshot? after) =>
        after is not null && before.CartId == after.CartId && before.Version == after.Version
        && before.CustomerUserId == after.CustomerUserId && before.Market == after.Market
        && before.Channel == after.Channel && before.Lines is not null && after.Lines is not null
        && before.BundleLines is not null && after.BundleLines is not null
        && before.Lines.SequenceEqual(after.Lines) && before.BundleLines.SequenceEqual(after.BundleLines);
}
