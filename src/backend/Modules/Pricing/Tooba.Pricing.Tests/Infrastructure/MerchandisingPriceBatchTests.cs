using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Pricing.Application.Ports;
using Tooba.Pricing.Contracts.Errors;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Pricing.Domain.Aggregates;
using Tooba.Pricing.Domain.Enums;
using Tooba.Pricing.Infrastructure.Adapters;
using Tooba.Pricing.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Pricing.Tests.Infrastructure;

public sealed class MerchandisingPriceBatchTests
{
    [Fact]
    public async Task Exact_pairs_only_and_ambiguous_or_expired_prices_are_not_substituted()
    {
        var options = new DbContextOptionsBuilder<PricingDbContext>()
            .UseInMemoryDatabase("merch-prices-" + Guid.NewGuid()).Options;
        var now = new DateTimeOffset(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);
        var campaignA = Guid.NewGuid();
        var campaignB = Guid.NewGuid();
        var offerA = Guid.NewGuid();
        var offerB = Guid.NewGuid();
        var offerC = Guid.NewGuid();

        AuthoredPrice Price(Guid campaign, Guid offer, decimal amount, DateTimeOffset? end = null,
            string currency = "IRR")
        {
            var price = AuthoredPrice.CreateMerchandisingCampaign(Guid.NewGuid(), offer, campaign,
                "IR", PriceChannel.Marketplace, amount, currency, now.AddDays(-2), end, now.AddDays(-2));
            price.Activate(now.AddDays(-2));
            return price;
        }

        await using (var write = new PricingDbContext(options))
        {
            write.Prices.AddRange(Price(campaignA, offerA, 100), Price(campaignB, offerB, 200),
                Price(campaignA, offerB, 999), Price(campaignB, offerA, 888),
                Price(campaignA, offerC, 50, now), Price(campaignA, offerC, 60, now),
                Price(campaignB, offerC, 4), Price(campaignB, offerC, 5),
                Price(campaignA, offerA, 300, currency: "USD"));
            await write.SaveChangesAsync();
        }

        await using var read = new PricingDbContext(options);
        ICheckoutMerchandisingPriceBatchLookup gateway = new PriceDirectory(read, new NoMutation(), new NoOfferRead());
        var first = new MerchandisingPriceKey(campaignA, offerA);
        var second = new MerchandisingPriceKey(campaignB, offerB);
        var quotes = await gateway.ResolveMerchandisingPricesAsync([first, second, first,
            new(campaignA, offerC), new(campaignB, offerC)], "IR", SalesChannel.Marketplace, "IRR", now, default);
        Assert.Equal(2, quotes.Count);
        Assert.Equal(100m, quotes[first].Amount);
        Assert.Equal(200m, quotes[second].Amount);
        var checkout = await gateway.ResolveCheckoutMerchandisingPricesAsync([first, second, new(campaignA, offerC)],
            "IR", SalesChannel.Marketplace, "IRR", now, default);
        Assert.Equal(2, checkout.Count);
        Assert.Equal(quotes[first], checkout[first]);
        Assert.Equal(quotes[second], checkout[second]);

        var overlap = await Assert.ThrowsAsync<SemanticException>(() => gateway.ResolveCheckoutMerchandisingPricesAsync(
            [first, new(campaignB, offerC)], "IR", SalesChannel.Marketplace, "IRR", now, default));
        Assert.Equal(PricingErrorCodes.Overlap, overlap.Error.Code);
        Assert.Empty(read.ChangeTracker.Entries());
    }

    private sealed class NoMutation : IPricingUseCaseGuard
    {
        public Task EnsureCanMutateAsync(CancellationToken token) => throw new NotSupportedException();
    }

    private sealed class NoOfferRead : IOfferLookupGateway
    {
        public Task<OfferReference?> FindOfferAsync(Guid id, CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, OfferReference>> FindOffersBatchAsync(IReadOnlyCollection<Guid> ids,
            CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, int>> CountOffersByCatalogVariantIdsAsync(IReadOnlyCollection<Guid> ids,
            CancellationToken token) => throw new NotSupportedException();
    }
}
