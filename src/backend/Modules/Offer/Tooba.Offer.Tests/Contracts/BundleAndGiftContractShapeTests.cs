using System.Text.Json;
using Xunit;
using Tooba.Offer.Contracts.Dtos;

namespace Tooba.Offer.Tests.Contracts;

public sealed class BundleAndGiftContractShapeTests
{
    [Fact]
    public void BundleDefinitionReference_roundtrips_json_with_fixed_all_of_components()
    {
        var offerA = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var offerB = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var bundleId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        var sellerId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        var original = new BundleDefinitionReference(
            bundleId,
            2,
            BundleCompositionMode.FixedAllOf,
            sellerId,
            "IRR",
            "a4f1c9d0e5b67382910fabcdef0123456789abcdef0123456789abcdef012345",
            [
                new BundleComponent(offerA, 1m, sellerId),
                new BundleComponent(offerB, 2m, sellerId),
            ],
            true);

        var json = JsonSerializer.Serialize(original);
        var copy = JsonSerializer.Deserialize<BundleDefinitionReference>(json);

        Assert.NotNull(copy);
        Assert.Equal(original.BundleId, copy.BundleId);
        Assert.Equal(original.BundleRevision, copy.BundleRevision);
        Assert.Equal(BundleCompositionMode.FixedAllOf, copy.CompositionMode);
        Assert.Equal(original.SellerPartyId, copy.SellerPartyId);
        Assert.Equal(original.Currency, copy.Currency);
        Assert.Equal(original.CompositionFingerprint, copy.CompositionFingerprint);
        Assert.Equal(original.IsPublishable, copy.IsPublishable);
        Assert.Null(copy.GateCode);
        Assert.Equal(2, copy.Components.Count);
        Assert.Equal(new BundleComponent(offerA, 1m, sellerId), copy.Components[0]);
        Assert.Equal(new BundleComponent(offerB, 2m, sellerId), copy.Components[1]);
    }

    [Fact]
    public void BundleCompositionPolicy_allows_only_fixed_all_of_and_gates_choose_n()
    {
        Assert.True(BundleCompositionPolicy.IsPublishable(BundleCompositionMode.FixedAllOf));
        Assert.Null(BundleCompositionPolicy.BlockingGateCode(BundleCompositionMode.FixedAllOf));

        Assert.False(BundleCompositionPolicy.IsPublishable(BundleCompositionMode.ChooseN));
        Assert.Equal(BundleCompositionPolicy.ChooseNGateCode, BundleCompositionPolicy.BlockingGateCode(BundleCompositionMode.ChooseN));
        Assert.Equal("GATE-CHOOSE-N", BundleCompositionPolicy.ChooseNGateCode);
    }

    [Fact]
    public void Gift_only_offer_is_independently_gift_eligible_without_sale_capability()
    {
        var offerId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        var fact = new OfferGiftEligibilityFact(offerId, true, SaleCapable: false, GiftCapable: true, EligibleForGift: true);

        var json = JsonSerializer.Serialize(fact);
        var copy = JsonSerializer.Deserialize<OfferGiftEligibilityFact>(json);

        Assert.Equal(fact, copy);
        Assert.False(copy!.SaleCapable);
        Assert.True(copy.GiftCapable);
        Assert.True(copy.EligibleForGift);
        Assert.Null(copy.ReasonCode);
    }

    [Fact]
    public void Unknown_or_unavailable_gift_facts_fail_closed()
    {
        var missing = new OfferGiftEligibilityFact(Guid.Empty, false, false, false, false, OfferBundleContractReasons.OfferNotFound);
        var unavailable = new OfferGiftAvailabilityFact(
            Guid.Parse("66666666-6666-6666-6666-666666666666"),
            true,
            true,
            false,
            0m,
            OfferBundleContractReasons.GiftUnavailable);
        var bundle = new BundleAvailabilityFact(
            Guid.Parse("77777777-7777-7777-7777-777777777777"),
            1,
            true,
            false,
            0m,
            [new BundleAvailabilityComponent(Guid.Parse("88888888-8888-8888-8888-888888888888"), 2m, 1m, false)],
            OfferBundleContractReasons.BundleUnavailable);

        Assert.False(missing.EligibleForGift);
        Assert.Equal("offer.gift.offer_not_found", missing.ReasonCode);
        Assert.False(unavailable.Available);
        Assert.Equal(0m, unavailable.AvailableQuantity);
        Assert.False(bundle.Available);
        Assert.Equal(0m, bundle.MaximumCompleteBundleUnits);
        Assert.False(bundle.Components[0].Sufficient);
    }
}
