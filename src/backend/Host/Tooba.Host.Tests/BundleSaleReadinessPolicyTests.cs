using Tooba.Catalog.Application.Bundles.Models;
using Tooba.Catalog.Infrastructure.Adapters;
using Tooba.Inventory.Contracts.Availability;
using Tooba.Offer.Contracts.Dtos;
using Xunit;

namespace Tooba.Host.Tests;

/// <summary>Sale readiness is distinct from gift capability, stock, and pricing.</summary>
public sealed class BundleSaleReadinessPolicyTests
{
    private readonly Guid owner = Guid.NewGuid();
    private readonly Guid a = Guid.NewGuid();
    private readonly Guid b = Guid.NewGuid();
    private readonly Guid variant = Guid.NewGuid();
    private readonly BundleRevisionKey key = new(Guid.NewGuid(), 1);

    private BundleSaleReadinessRequest Request => new([key], owner, "USD", SalesChannel.Marketplace);
    private BundleDefinitionReference Definition => new(key.BundleId, key.BundleRevision, BundleCompositionMode.FixedAllOf,
        owner, "USD", "verified", [new(a, 2m, owner), new(b, 0.5m, owner)], true);
    private Dictionary<Guid, OfferReference> Offers => new()
    {
        [a] = new(a, variant, owner, SalesChannel.Marketplace, OfferStatus.Active, null),
        [b] = new(b, variant, owner, SalesChannel.Marketplace, OfferStatus.Active, null)
    };
    private Dictionary<Guid, OfferGiftEligibilityFact> Capabilities => new()
    {
        [a] = new(a, true, true, false, false),
        [b] = new(b, true, true, true, true)
    };
    private Dictionary<Guid, InventoryAvailability> Stock => new()
    {
        [a] = new(a, variant, 7m, 0m, 7m, []),
        [b] = new(b, variant, 1.25m, 0m, 1.25m, [])
    };

    [Fact]
    public void Exact_requests_are_bounded_and_revision_pairs_are_distinct()
    {
        Assert.True(BundleSaleReadinessPolicy.IsValidRequest(Request with { Keys = [key, key with { BundleRevision = 2 }] }));
        Assert.False(BundleSaleReadinessPolicy.IsValidRequest(Request with { Keys = [key, key] }));
        Assert.False(BundleSaleReadinessPolicy.IsValidRequest(Request with { Keys = Enumerable.Range(1, 61).Select(x => key with { BundleRevision = x }).ToArray() }));
        Assert.False(BundleSaleReadinessPolicy.IsValidRequest(Request with { SellerPartyId = Guid.Empty }));
        Assert.False(BundleSaleReadinessPolicy.IsValidRequest(Request with { Currency = "usd" }));
    }

    [Fact]
    public void Sale_only_and_dual_capability_use_the_complete_bundle_minimum()
    {
        var ready = BundleSaleReadinessPolicy.Evaluate(Request, key, Definition, Offers, Capabilities, Stock);
        Assert.True(ready.SaleCapable);
        Assert.True(ready.Available);
        Assert.Equal(2m, ready.MaximumCompleteBundleUnits);
        var zero = Stock;
        zero[b] = zero[b] with { Available = 0m };
        var exhausted = BundleSaleReadinessPolicy.Evaluate(Request, key, Definition, Offers, Capabilities, zero);
        Assert.True(exhausted.SaleCapable);
        Assert.False(exhausted.Available);
        Assert.Equal(0m, exhausted.MaximumCompleteBundleUnits);
        zero.Remove(b);
        Assert.Equal(OfferBundleContractReasons.SourceUnavailable,
            BundleSaleReadinessPolicy.Evaluate(Request, key, Definition, Offers, Capabilities, zero).ReasonCode);
    }

    [Fact]
    public void Identity_channel_capability_and_composition_mismatches_fail_closed()
    {
        var capabilities = Capabilities;
        capabilities[b] = capabilities[b] with { SaleCapable = false };
        Assert.False(BundleSaleReadinessPolicy.Evaluate(Request, key, Definition, Offers, capabilities, Stock).SaleCapable);
        var offers = Offers;
        offers[b] = offers[b] with { Channel = SalesChannel.Direct };
        Assert.False(BundleSaleReadinessPolicy.Evaluate(Request, key, Definition, offers, Capabilities, Stock).SaleCapable);
        offers = Offers;
        offers[b] = offers[b] with { SellerPartyId = Guid.NewGuid() };
        Assert.False(BundleSaleReadinessPolicy.Evaluate(Request, key, Definition, offers, Capabilities, Stock).SaleCapable);
        Assert.False(BundleSaleReadinessPolicy.Evaluate(Request, key,
            Definition with { BundleRevision = 2 }, Offers, Capabilities, Stock).SaleCapable);
        Assert.False(BundleSaleReadinessPolicy.Evaluate(Request, key,
            Definition with { CompositionMode = BundleCompositionMode.ChooseN, IsPublishable = false }, Offers, Capabilities, Stock).SaleCapable);
        Assert.False(BundleSaleReadinessPolicy.Evaluate(Request, key,
            Definition with { Components = [new(a, 1m, owner), new(b, 1m, Guid.NewGuid())] }, Offers, Capabilities, Stock).SaleCapable);
        var stock = Stock;
        stock[b] = stock[b] with { CatalogVariantId = Guid.NewGuid() };
        Assert.False(BundleSaleReadinessPolicy.Evaluate(Request, key, Definition, Offers, Capabilities, stock).Available);
    }

    [Fact]
    public void Missing_owner_facts_and_stock_are_distinguished()
    {
        var capabilities = Capabilities;
        capabilities.Remove(a);
        var missingCapability = BundleSaleReadinessPolicy.Evaluate(Request, key, Definition, Offers, capabilities, Stock);
        Assert.False(missingCapability.SaleCapable);
        Assert.Equal(OfferBundleContractReasons.SourceUnavailable, missingCapability.ReasonCode);
        var missingStock = BundleSaleReadinessPolicy.Evaluate(Request, key, Definition, Offers, Capabilities,
            new Dictionary<Guid, InventoryAvailability>());
        Assert.True(missingStock.SaleCapable);
        Assert.False(missingStock.Available);
        Assert.Equal(OfferBundleContractReasons.SourceUnavailable, missingStock.ReasonCode);
        var foreignOffer = Offers;
        foreignOffer[a] = foreignOffer[a] with { OfferId = b };
        Assert.False(BundleSaleReadinessPolicy.Evaluate(Request, key, Definition, foreignOffer, Capabilities, Stock).SaleCapable);
    }

    [Fact]
    public void Exact_quantity_bounds_reject_database_overflow_and_fractional_complete_pack()
    {
        Assert.True(BundleCompositionFingerprint.IsValidQuantity(999999999999.999999m));
        Assert.False(BundleCompositionFingerprint.IsValidQuantity(1000000000000m));
        Assert.False(BundleCompositionFingerprint.IsValidQuantity(0.0000001m));
        var stock = Stock;
        stock[b] = stock[b] with { Available = 1.499999m };
        var readiness = BundleSaleReadinessPolicy.Evaluate(Request, key, Definition, Offers, Capabilities, stock);
        Assert.True(readiness.SaleCapable);
        Assert.Equal(2m, readiness.MaximumCompleteBundleUnits);
        var oversized = Definition with { Components = [new(a, 1000000000000m, owner)] };
        Assert.False(BundleSaleReadinessPolicy.Evaluate(Request, key, oversized, Offers, Capabilities, Stock).SaleCapable);
    }

    [Fact]
    public void Revision_shape_preserves_historical_digest_and_rejects_bad_components()
    {
        var model = new BundleRevisionWriteModel(key.BundleId, 1, "fixed_all_of", owner, "USD", null,
            [new(a, 1m, owner), new(b, 0.000001m, owner)]);
        Assert.True(BundleCompositionFingerprint.HasValidShape(model, "fixed_all_of", "USD"));
        var digest = BundleCompositionFingerprint.Compute(model, "fixed_all_of", "USD");
        Assert.Equal(digest, BundleCompositionFingerprint.Compute(model with { Components = model.Components.Reverse().ToArray() }, "fixed_all_of", "USD"));
        Assert.NotEqual(digest, BundleCompositionFingerprint.Compute(model with { BundleRevision = 2 }, "fixed_all_of", "USD"));
        Assert.False(BundleCompositionFingerprint.HasValidShape(model with { Components = [new(a, 1m, owner), new(a, 1m, owner)] }, "fixed_all_of", "USD"));
        Assert.False(BundleCompositionFingerprint.HasValidShape(model with { Components = [new(a, 0.0000001m, owner)] }, "fixed_all_of", "USD"));
        Assert.False(BundleCompositionFingerprint.HasValidShape(model with { Components = [new(a, 1m, Guid.NewGuid())] }, "fixed_all_of", "USD"));
    }
}
