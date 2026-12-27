using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Cart.Contracts.Errors;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Promotion.Infrastructure.Directories;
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
        Assert.Equal(new[] { first.LineId, third.LineId }, groups["IRR"].Select(x => x.LineId));
        var usd = Assert.Single(groups["USD"]);
        Assert.Equal(second.LineId, usd.LineId);
        Assert.Equal(second.MerchandisingCampaignId, usd.MerchandisingCampaignId);
        Assert.Equal(second.Quantity, usd.Quantity);
        Assert.Equal(second.SellerId, usd.SellerId);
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
    public void Version_owner_currency_or_quantity_change_invalidates_preview()
    {
        var line = Line("IRR");
        var cart = Cart(line);
        Assert.True(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Lines = new[] { line } }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, null));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Version = 2 }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { CustomerUserId = Guid.NewGuid() }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Lines = new[] { line with { Currency = "USD" } } }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Lines = new[] { line with { Quantity = 3m } } }));
    }
}
