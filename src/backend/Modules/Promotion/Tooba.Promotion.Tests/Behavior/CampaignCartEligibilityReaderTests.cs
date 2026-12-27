using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Cart.Contracts.Errors;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Application.Promotions.Queries;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCartEligibilityReaderTests
{
    private static CartEligibilityLine Line(string? currency) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1.25m, currency, null);

    private static CartEligibilitySnapshot Cart(params CartEligibilityLine[] lines) =>
        new(Guid.NewGuid(), 1, Guid.NewGuid(), "IR", SalesChannel.Marketplace, lines);

    [Fact]
    public void Currency_partitions_preserve_all_authoritative_lines_and_merchandising_identity()
    {
        var first = Line("IRR");
        var second = Line("USD") with { MerchandisingCampaignId = Guid.NewGuid() };
        var third = Line("IRR");
        var groups = CampaignCartEligibilityReader.Partition(Cart(first, second, third));
        Assert.Equal(2, groups.Count);
        Assert.Equal(new[] { first.LineId, third.LineId }, groups["IRR"].Offers.Select(x => x.LineId));
        var usd = Assert.Single(groups["USD"].Offers);
        Assert.Equal(second.LineId, usd.LineId);
        Assert.Equal(second.MerchandisingCampaignId, usd.MerchandisingCampaignId);
        Assert.Equal(second.Quantity, usd.Quantity);
        Assert.Equal(second.SellerId, usd.SellerId);
    }

    [Fact]
    public void Mixed_bundle_and_offer_partitions_preserve_types_and_reject_cross_type_duplicate_line_ids()
    {
        var offer = Line("IRR");
        var bundle = new CartEligibilityBundleLine(Guid.NewGuid(), new(Guid.NewGuid(), 2),
            offer.SellerId, 3, "USD", new string('a', 64));
        var cart = Cart(offer) with { BundleLines = [bundle] };
        var partitions = CampaignCartEligibilityReader.Partition(cart);
        Assert.Equal(2, partitions.Count);
        Assert.Equal(offer.LineId, Assert.Single(partitions["IRR"].Offers).LineId);
        Assert.Empty(partitions["IRR"].Bundles);
        Assert.Empty(partitions["USD"].Offers);
        Assert.Equal(bundle, Assert.Single(partitions["USD"].Bundles));
        Assert.Throws<SemanticException>(() => CampaignCartEligibilityReader.Partition(
            cart with { BundleLines = [bundle with { LineId = offer.LineId }] }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart,
            cart with { BundleLines = [bundle with { Key = bundle.Key with { BundleRevision = 3 } }] }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart,
            cart with { BundleLines = [bundle with { CompositionFingerprint = new string('b', 64) }] }));
        Assert.True(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { BundleLines = [bundle] }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("irr")]
    public void Missing_or_invalid_currency_is_not_replaced_or_dropped(string? currency)
    {
        var ex = Assert.Throws<SemanticException>(() =>
            CampaignCartEligibilityReader.Partition(Cart(Line("IRR"), Line(currency))));
        Assert.Equal(CartErrorCodes.LineCurrencyMissing, ex.Error.Code);
    }

    [Fact]
    public void Reward_query_diagnostic_string_does_not_expose_cart_or_guest_secret()
    {
        var query = new EvaluateCampaignRewardBatchQuery(Guid.NewGuid(), "guest-secret-test");
        Assert.Equal(nameof(EvaluateCampaignRewardBatchQuery), query.ToString());
    }

    [Fact]
    public void Version_owner_currency_or_quantity_change_invalidates_preview()
    {
        var line = Line("IRR");
        var cart = Cart(line);
        Assert.True(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Lines = new[] { line } }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, null));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Lines = null! }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { BundleLines = null! }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Version = 2 }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { CustomerUserId = Guid.NewGuid() }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Lines = new[] { line with { Currency = "USD" } } }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Lines = new[] { line with { Quantity = 3m } } }));
    }
}
