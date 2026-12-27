using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts.Ports;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Contracts.Merchandising;
using Tooba.Promotion.Infrastructure.Merchandising;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignPurchaseFactReaderTests
{
    private readonly AuthorizedOfferPurchase line = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1.25m, "IRR");

    private OfferReference Identity => new(line.OfferId, line.VariantId, line.SellerId,
        SalesChannel.Marketplace, OfferStatus.Active, null);
    private OfferGiftEligibilityFact Capability => new(line.OfferId, true, true, false, false);
    private PriceQuote Quote => new(Guid.NewGuid(), line.OfferId, "IR", SalesChannel.Marketplace,
        200m, line.Currency, true, true);
    private CatalogPromotionPurchaseFact Product => new(line.VariantId, Guid.NewGuid(), Guid.NewGuid(),
        new HashSet<Guid>(), new HashSet<Guid>());

    [Fact]
    public void Only_active_sale_capable_identity_in_exact_owner_and_channel_is_admitted()
    {
        Assert.True(CampaignPurchaseFactReader.HasSaleIdentity(line, Identity, Capability, SalesChannel.Marketplace));
        Assert.False(CampaignPurchaseFactReader.HasSaleIdentity(line, Identity with { SellerPartyId = Guid.NewGuid() }, Capability, SalesChannel.Marketplace));
        Assert.False(CampaignPurchaseFactReader.HasSaleIdentity(line, Identity with { CatalogVariantId = Guid.NewGuid() }, Capability, SalesChannel.Marketplace));
        Assert.False(CampaignPurchaseFactReader.HasSaleIdentity(line, Identity with { Status = OfferStatus.Suspended }, Capability, SalesChannel.Marketplace));
        Assert.False(CampaignPurchaseFactReader.HasSaleIdentity(line, Identity, Capability with { SaleCapable = false, GiftCapable = true }, SalesChannel.Marketplace));
        Assert.False(CampaignPurchaseFactReader.HasSaleIdentity(line, Identity, Capability, SalesChannel.Direct));
        Assert.False(CampaignPurchaseFactReader.HasSaleIdentity(line, Identity with { MinimumOrderQuantity = 2 }, Capability, SalesChannel.Marketplace));
    }

    [Fact]
    public void Batch_fact_uses_authoritative_unit_price_and_preserves_fractional_quantity()
    {
        var product = Product;
        var quote = Quote;
        var fact = CampaignPurchaseFactReader.BuildLine(line, Identity, product, quote, 100, "IR", "IRR", SalesChannel.Marketplace);
        Assert.Equal(1.25m, fact.Quantity);
        Assert.Equal(200m, fact.SalePrice);
        Assert.Equal(250m, fact.MerchandiseAmount);
        Assert.Equal(100m, fact.UnitGrams);
        Assert.Equal(product.ProductId, fact.ProductId);
        Assert.Equal(line.SellerId, fact.SellerId);
        Assert.Equal(quote.PriceId, fact.PriceId);
    }

    [Fact]
    public void Missing_foreign_tax_inclusive_or_merchandising_price_is_never_a_fabricated_base_price()
    {
        var product = Product;
        foreach (var quote in new PriceQuote?[] { null, Quote with { Currency = "USD" },
            Quote with { Market = "US" }, Quote with { OfferId = Guid.NewGuid() },
            Quote with { Channel = SalesChannel.Direct }, Quote with { TaxExclusive = false },
            Quote with { IsAuthored = false } })
        {
            var fact = CampaignPurchaseFactReader.BuildLine(line, Identity, product, quote, null, "IR", "IRR", SalesChannel.Marketplace);
            Assert.Null(fact.SalePrice);
            Assert.Null(fact.MerchandiseAmount);
            Assert.Null(fact.UnitGrams);
            Assert.Null(fact.PriceId);
        }

        var promotional = CampaignPurchaseFactReader.BuildLine(line with { MerchandisingCampaignId = Guid.NewGuid() },
            Identity, product, Quote, -1, "IR", "IRR", SalesChannel.Marketplace);
        Assert.Null(promotional.SalePrice);
        Assert.Null(promotional.MerchandiseAmount);
        Assert.Null(promotional.UnitGrams);
    }

    [Fact]
    public void Card_reference_has_verified_price_but_never_has_purchased_quantity_or_subtotal()
    {
        var card = line with { LineId = line.OfferId, Quantity = 0 };
        var identity = Identity with { MinimumOrderQuantity = 2 };
        Assert.True(CampaignPurchaseFactReader.HasSaleIdentity(card, identity, Capability, SalesChannel.Marketplace, card: true));
        var quote = Quote;
        var fact = CampaignPurchaseFactReader.BuildLine(card, identity, Product, quote, null, "IR", "IRR", SalesChannel.Marketplace);
        Assert.True(fact.IsCardReference);
        Assert.False(fact.HasValidIdentity);
        Assert.Equal(quote.PriceId, fact.PriceId);
        Assert.Null(fact.MerchandiseAmount);
    }

    [Fact]
    public void Marketplace_merchandising_uses_explicit_deployment_store_without_alpha_fallback()
    {
        var commerce = new CommerceContext(new EditionContext(ToobaEdition.Marketplace, "market-test"),
            null, new ConnectionReference("market-db"), "test");
        var store = new StoreCommerceContext("IR", "IRR", "Marketplace");
        var id = Guid.NewGuid();
        Assert.Null(MerchandisingStoreScope.Resolve(null, store));
        Assert.Null(MerchandisingStoreScope.Resolve(commerce, null));
        Assert.Null(MerchandisingStoreScope.Resolve(commerce, store));
        Assert.Null(MerchandisingStoreScope.Resolve(commerce, store with { MerchandisingStoreId = Guid.Empty }));
        Assert.Equal(id, MerchandisingStoreScope.Resolve(commerce, store with { MerchandisingStoreId = id }));
        IMerchandisingStoreScope storefront = new MerchandisingStoreScope(
            new FixedCommerce(commerce), new FixedStoreCommerce(store with { MerchandisingStoreId = id }));
        Assert.Equal(id, storefront.ResolveStoreId());
        storefront = new MerchandisingStoreScope(new FixedCommerce(commerce), new FixedStoreCommerce(store));
        Assert.Null(storefront.ResolveStoreId());
    }

    [Fact]
    public void SingleStore_merchandising_uses_the_active_tenants_explicit_binding_and_preserves_legacy_identity()
    {
        var reference = new ConnectionReference("shop-a-db");
        var tenant = new TenantContext(new TenantId("shop-a"), TenantStatus.Active, reference,
            null, null, "IR", "a.example", "a.example");
        var commerce = new CommerceContext(new EditionContext(ToobaEdition.SingleStore, "stores-test"),
            tenant, reference, "test");
        var store = new StoreCommerceContext("IR", "IRR", "Direct");
        var id = Guid.NewGuid();
        var configured = store with { MerchandisingStoreId = id };
        Assert.Equal(id, MerchandisingStoreScope.Resolve(commerce, configured));
        Assert.Equal(id, MerchandisingStoreScope.Resolve(commerce with
            { Tenant = tenant with { ResolvedHost = "a-alias.example" } }, configured));
        Assert.Null(MerchandisingStoreScope.Resolve(commerce, store));
        Assert.Null(MerchandisingStoreScope.Resolve(commerce, configured with { MerchandisingStoreId = Guid.Empty }));
        Assert.Null(MerchandisingStoreScope.Resolve(commerce with { DatabaseConnectionReference = new("other-db") }, configured));
        Assert.Null(MerchandisingStoreScope.Resolve(commerce with { Tenant = tenant with { Status = TenantStatus.Suspended } }, configured));
        Assert.Null(MerchandisingStoreScope.Resolve(commerce with { Tenant = tenant with { TenantId = new("") } }, configured));
        Assert.Null(MerchandisingStoreScope.Resolve(commerce with { Tenant = null }, configured));

        var legacy = Guid.NewGuid();
        var legacyCommerce = commerce with { Tenant = tenant with { TenantId = new(legacy.ToString("D")) } };
        Assert.Equal(legacy, MerchandisingStoreScope.Resolve(legacyCommerce, store));
        Assert.Equal(id, MerchandisingStoreScope.Resolve(legacyCommerce, configured));
        Assert.Null(MerchandisingStoreScope.Resolve(legacyCommerce, store with { MerchandisingStoreId = Guid.Empty }));
        var alpha = commerce with { Tenant = tenant with { TenantId = new("store-alpha") } };
        Assert.Equal(MerchandisingDevelopmentIds.StoreAlphaId, MerchandisingStoreScope.Resolve(alpha, store));
        Assert.Equal(id, MerchandisingStoreScope.Resolve(alpha, configured));
    }

    private sealed record FixedCommerce(CommerceContext? Current) : ICurrentCommerceContext;
    private sealed record FixedStoreCommerce(StoreCommerceContext? Current) : ICurrentStoreCommerceContext;

    [Fact]
    public void Campaign_price_requires_exact_verified_campaign_and_scopes()
    {
        var campaign = Guid.NewGuid();
        var promotional = line with { MerchandisingCampaignId = campaign };
        var fact = CampaignPurchaseFactReader.BuildLine(promotional, Identity, Product, Quote, null,
            "IR", "IRR", SalesChannel.Marketplace, campaign);
        Assert.Equal(200m, fact.SalePrice);
        Assert.Equal(250m, fact.MerchandiseAmount);
        Assert.Equal(campaign, fact.MerchandisingCampaignId);

        var wrong = CampaignPurchaseFactReader.BuildLine(promotional, Identity, Product, Quote, null,
            "IR", "IRR", SalesChannel.Marketplace, Guid.NewGuid());
        Assert.Null(wrong.SalePrice);
        var missing = CampaignPurchaseFactReader.BuildLine(promotional, Identity, Product, null, null,
            "IR", "IRR", SalesChannel.Marketplace, campaign);
        Assert.Null(missing.MerchandiseAmount);
    }
}
