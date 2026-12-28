using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Cart.Contracts.Errors;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignBundlePurchaseFactReaderTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly SalesChannel Channel = SalesChannel.Marketplace;

    [Fact]
    public async Task Exact_bundle_lines_share_owner_batch_but_retain_whole_price_quantity_and_weight()
    {
        var owner = new Owners();
        var first = owner.Line(1);
        var second = owner.Line(2);
        var facts = await owner.Reader.ReadAsync([first, second], "IR", "USD", Channel, Now, default);
        Assert.Equal(2, facts.Count);
        Assert.All(facts, fact =>
        {
            Assert.True(fact.HasValidIdentity);
            Assert.Null(fact.OfferId);
            Assert.Null(fact.VariantId);
            Assert.Null(fact.ProductId);
            Assert.Equal(owner.Key.BundleId, fact.Bundle!.BundleId);
            Assert.Equal(owner.Key.BundleRevision, fact.Bundle.BundleRevision);
            Assert.Equal(owner.Fingerprint, fact.BundleCompositionFingerprint);
            Assert.Equal(owner.Quote.PriceId, fact.PriceId);
            Assert.Equal(2, fact.PriceCurrencyScale);
            Assert.Equal(19.95m, fact.SalePrice);
            Assert.Equal(575m, fact.UnitGrams);
        });
        Assert.Equal(19.95m, facts.Single(x => x.LineId == first.LineId).MerchandiseAmount);
        Assert.Equal(39.90m, facts.Single(x => x.LineId == second.LineId).MerchandiseAmount);
        Assert.Equal(1, owner.DefinitionCalls);
        Assert.Equal(1, owner.ReadinessCalls);
        Assert.Equal(1, owner.PriceCalls);

        owner.Quote = owner.Quote with { CompositionFingerprint = new string('b', 64) };
        owner.Weights.Remove(owner.SecondVariant);
        var missing = Assert.Single(await owner.Reader.ReadAsync([first], "IR", "USD", Channel, Now, default));
        Assert.Null(missing.SalePrice);
        Assert.Null(missing.PriceId);
        Assert.Null(missing.MerchandiseAmount);
        Assert.Null(missing.UnitGrams);
    }

    [Fact]
    public async Task Invalid_version_owner_or_aggregate_readiness_never_silently_drops_a_bundle_line()
    {
        var owner = new Owners();
        var a = owner.Line(2);
        var b = owner.Line(2);
        var ex = await Assert.ThrowsAsync<SemanticException>(() =>
            owner.Reader.ReadAsync([a, b], "IR", "USD", Channel, Now, default));
        Assert.Equal(CartErrorCodes.OfferUnavailable, ex.Error.Code);
        Assert.Equal(0, owner.PriceCalls);

        foreach (var invalid in new[]
        {
            a with { Key = a.Key with { BundleRevision = 3 } },
            a with { SellerId = Guid.NewGuid() },
            a with { CompositionFingerprint = new string('b', 64) },
            a with { Quantity = 1.5m }
        })
            await Assert.ThrowsAsync<SemanticException>(() =>
                owner.Reader.ReadAsync([invalid], "IR", "USD", Channel, Now, default));
        Assert.Equal(0, owner.PriceCalls);
    }

    private sealed class Owners : ICurrentCommerceContext, ICurrentStoreCommerceContext, IOfferBundleLookup,
        IBundlePriceLookupGateway, IOfferLookupGateway, ICatalogCheckoutLookup
    {
        public BundleRevisionKey Key { get; } = new(Guid.NewGuid(), 2);
        public Guid Seller { get; } = Guid.NewGuid();
        public string Fingerprint { get; } = new('a', 64);
        private Guid FirstOffer { get; } = Guid.NewGuid();
        private Guid SecondOffer { get; } = Guid.NewGuid();
        private Guid FirstVariant { get; } = Guid.NewGuid();
        public Guid SecondVariant { get; } = Guid.NewGuid();
        public Dictionary<Guid, long?> Weights { get; }
        public BundleBasePriceQuote Quote { get; set; }
        public int DefinitionCalls, ReadinessCalls, PriceCalls;
        public CommerceContext? Current { get; } = new(new EditionContext(ToobaEdition.Marketplace, "test-market"),
            null, new ConnectionReference("market"), "test");
        StoreCommerceContext? ICurrentStoreCommerceContext.Current { get; } = new("IR", "IRR", "Marketplace");
        public CampaignBundlePurchaseFactReader Reader => new(this, this, this, this, this);

        public Owners()
        {
            Quote = new(Guid.NewGuid(), Key, Seller, "IR", Channel, "USD", 2, 19.95m, Fingerprint, Now.AddDays(-1), null, null);
            Weights = new() { [FirstVariant] = 100, [SecondVariant] = 250 };
        }
        public CartEligibilityBundleLine Line(decimal units) => new(Guid.NewGuid(), Key, Seller, units, "USD", Fingerprint);
        private BundleDefinitionReference Definition => new(Key.BundleId, Key.BundleRevision, BundleCompositionMode.FixedAllOf,
            Seller, "USD", Fingerprint, [new(FirstOffer, 2, Seller), new(SecondOffer, 1.5m, Seller)], true);
        public Task<IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference>> FindBundlesBatchAsync(
            IReadOnlyCollection<BundleRevisionKey> keys, CancellationToken token)
        {
            DefinitionCalls++;
            return Task.FromResult<IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference>>(
                keys.Contains(Key) ? new Dictionary<BundleRevisionKey, BundleDefinitionReference> { [Key] = Definition } : new Dictionary<BundleRevisionKey, BundleDefinitionReference>());
        }
        public Task<IReadOnlyDictionary<BundleRevisionKey, BundleSaleReadinessFact>> GetSaleReadinessBatchAsync(
            BundleSaleReadinessRequest request, CancellationToken token)
        {
            ReadinessCalls++;
            Assert.Equal(Key, Assert.Single(request.Keys));
            Assert.Equal(Seller, request.SellerPartyId);
            Assert.Equal("USD", request.Currency);
            Assert.Equal(Channel, request.Channel);
            return Task.FromResult<IReadOnlyDictionary<BundleRevisionKey, BundleSaleReadinessFact>>(
                new Dictionary<BundleRevisionKey, BundleSaleReadinessFact> { [Key] = new(Key, true, true, 3, Fingerprint) });
        }
        public async Task<IReadOnlyDictionary<BundleRevisionKey, BundleSaleProof>> GetSaleProofBatchAsync(
            BundleSaleProofRequest request, CancellationToken token)
        {
            var target = Assert.Single(request.Targets);
            var definitions = await FindBundlesBatchAsync([target.Key], token);
            if (!definitions.TryGetValue(target.Key, out var definition) || definition.SellerPartyId != target.SellerPartyId)
                return new Dictionary<BundleRevisionKey, BundleSaleProof>();
            var ready = await GetSaleReadinessBatchAsync(new([target.Key], target.SellerPartyId, request.Currency, request.Channel), token);
            var facts = await FindOffersBatchAsync([FirstOffer, SecondOffer], token);
            return new Dictionary<BundleRevisionKey, BundleSaleProof> { [target.Key] = new(definition, ready[target.Key],
                definition.Components.Select(c => new BundleSaleComponentProof(c.OfferId, facts[c.OfferId],
                    new(c.OfferId, true, true, true, true), 100m)).ToArray()) };
        }
        public Task<IReadOnlyDictionary<BundleRevisionKey, BundleBasePriceQuote>> ResolveBundlePricesBatchAsync(
            BundlePriceResolution request, CancellationToken token)
        {
            PriceCalls++;
            Assert.Equal(new BundlePriceTarget(Key, Seller, Fingerprint), Assert.Single(request.Targets));
            Assert.Equal(Now, request.At);
            Assert.Equal("USD", request.Currency);
            return Task.FromResult<IReadOnlyDictionary<BundleRevisionKey, BundleBasePriceQuote>>(
                new Dictionary<BundleRevisionKey, BundleBasePriceQuote> { [Key] = Quote });
        }
        public Task<IReadOnlyDictionary<Guid, OfferReference>> FindOffersBatchAsync(IReadOnlyCollection<Guid> ids, CancellationToken token)
        {
            Assert.Equal(2, ids.Count);
            return Task.FromResult<IReadOnlyDictionary<Guid, OfferReference>>(new Dictionary<Guid, OfferReference>
            {
                [FirstOffer] = new(FirstOffer, FirstVariant, Seller, Channel, OfferStatus.Active, null),
                [SecondOffer] = new(SecondOffer, SecondVariant, Seller, Channel, OfferStatus.Active, null)
            });
        }
        public Task<IReadOnlyDictionary<Guid, long?>> GetShippingWeightGramsByVariantIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken token) =>
            Task.FromResult<IReadOnlyDictionary<Guid, long?>>(Weights);
        public Task<BundleDefinitionReference?> FindBundleAsync(Guid id, long revision, CancellationToken token) => throw new NotSupportedException();
        public Task<BundleAvailabilityFact?> GetBundleAvailabilityAsync(Guid id, long revision, CancellationToken token) => throw new NotSupportedException();
        public Task<OfferReference?> FindOfferAsync(Guid id, CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, int>> CountOffersByCatalogVariantIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, Guid?>> GetPrimaryCategoryIdsByVariantIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, EffectiveQuantityPolicy>> GetEffectiveQuantityPoliciesForVariantIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken token) => throw new NotSupportedException();
        public Task<QuantityRoundingMode> GetGlobalRoundingModeAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, CatalogPhysicalSpecificationFacts>> GetPhysicalSpecificationsByVariantIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken token) => throw new NotSupportedException();
    }
}
