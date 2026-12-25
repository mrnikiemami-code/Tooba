using Microsoft.EntityFrameworkCore;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Pricing.Application.Ports;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Pricing.Domain.Aggregates;
using Tooba.Pricing.Domain.Enums;
using Tooba.Pricing.Infrastructure.Adapters;
using Tooba.Pricing.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Pricing.Tests.Infrastructure;

public sealed class AuthoredBundlePriceReadTests
{
    [Fact]
    public async Task Independent_read_preserves_future_historical_and_retired_prices_and_denies_other_scope()
    {
        var options = new DbContextOptionsBuilder<PricingDbContext>()
            .UseInMemoryDatabase("authored-bundle-price-" + Guid.NewGuid().ToString("N")).Options;
        var bundle = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var start = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var old = AuthoredBundlePrice.Create(first, actor, bundle, 1, seller, new string('a', 64), "IR",
            PriceChannel.Marketplace, "KWD", 3, 1.234m, start, start.AddDays(1), start.AddDays(-1));
        old.Retire(actor, start.AddHours(1).AddTicks(9));
        var next = AuthoredBundlePrice.Create(second, actor, bundle, 2, seller, new string('b', 64), "IR",
            PriceChannel.Marketplace, "KWD", 3, 2.345m, start.AddDays(2), null, start.AddDays(-1));
        await using (var write = new PricingDbContext(options))
        {
            write.BundlePrices.AddRange(old, next);
            await write.SaveChangesAsync();
        }

        await using var read = new PricingDbContext(options);
        var commerce = new Commerce { Current = new("IR", "USD", "Marketplace") };
        IBundlePriceLookupGateway gateway = new PriceDirectory(read, new NoMutation(), new NoOfferRead(),
            storeCommerce: commerce);
        var request = new AuthoredBundlePriceRead(first, seller, "IR", SalesChannel.Marketplace);
        var retired = Assert.IsType<BundleBasePriceQuote>(await gateway.ReadAuthoredBundlePriceAsync(request, default));
        Assert.Equal(new BundleRevisionKey(bundle, 1), retired.Key);
        Assert.Equal(1.234m, retired.Amount);
        Assert.Equal(3, retired.CurrencyScale);
        Assert.Equal("KWD", retired.Currency);
        Assert.Equal(start.AddDays(1), retired.ValidTo);
        Assert.Equal(start.AddHours(1), retired.RetiredAt);
        Assert.Equal(new string('a', 64), retired.CompositionFingerprint);

        var future = Assert.IsType<BundleBasePriceQuote>(await gateway.ReadAuthoredBundlePriceAsync(
            request with { PriceId = second }, default));
        Assert.Equal(new BundleRevisionKey(bundle, 2), future.Key);
        Assert.Equal(2.345m, future.Amount);
        Assert.Null(future.RetiredAt);
        Assert.Equal(start.AddDays(2), future.ValidFrom);
        Assert.Null(await gateway.ReadAuthoredBundlePriceAsync(request with { SellerPartyId = Guid.NewGuid() }, default));
        Assert.Null(await gateway.ReadAuthoredBundlePriceAsync(request with { PriceId = Guid.NewGuid() }, default));
        Assert.Null(await gateway.ReadAuthoredBundlePriceAsync(request with { Market = "OTHER" }, default));
        Assert.Null(await gateway.ReadAuthoredBundlePriceAsync(request with { Channel = SalesChannel.Direct }, default));

        commerce.Current = new("OTHER", "USD", "Marketplace");
        Assert.Null(await gateway.ReadAuthoredBundlePriceAsync(request with { Market = "OTHER" }, default));
        commerce.Current = new("IR", "USD", "Direct");
        Assert.Null(await gateway.ReadAuthoredBundlePriceAsync(request with { Channel = SalesChannel.Direct }, default));
        commerce.Current = new("IR", "USD", "1");
        Assert.Null(await gateway.ReadAuthoredBundlePriceAsync(request, default));
        commerce.Current = null;
        Assert.Null(await gateway.ReadAuthoredBundlePriceAsync(request, default));
        Assert.Empty(read.ChangeTracker.Entries());
    }

    private sealed class Commerce : ICurrentStoreCommerceContext
    {
        public StoreCommerceContext? Current { get; set; }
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
