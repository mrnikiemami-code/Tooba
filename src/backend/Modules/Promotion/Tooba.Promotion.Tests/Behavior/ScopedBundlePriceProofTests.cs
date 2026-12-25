using Tooba.Offer.Contracts.Dtos;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class ScopedBundlePriceProofTests
{
    [Fact]
    public void Bundle_proof_requires_exact_authoritative_whole_amount_and_live_readiness()
    {
        var key = new BundleRevisionKey(Guid.NewGuid(), 3);
        var seller = Guid.NewGuid();
        var digest = new string('a', 64);
        var now = new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);
        var target = new BundlePriceTarget(key, seller, digest);
        var request = new BundlePriceResolution([target], "IR", SalesChannel.Marketplace, "USD", now);
        var ready = new BundleSaleReadinessFact(key, true, true, 1, digest);
        var quote = new BundleBasePriceQuote(Guid.NewGuid(), key, seller, "IR", SalesChannel.Marketplace,
            "USD", 2, 19.95m, digest, now.AddDays(-1), now.AddDays(1), null);

        Assert.True(ItemScopeResolver.TryBundlePriceFact(target, ready, quote, request, 2, out var fact));
        Assert.Equal(1995L, fact!.BasePriceMinor);
        Assert.Equal(3L, fact.Key.BundleRevision);
        Assert.Equal(quote.PriceId, fact.PriceId);

        Assert.False(ItemScopeResolver.TryBundlePriceFact(target, ready with { Available = false }, quote, request, 2, out _));
        Assert.False(ItemScopeResolver.TryBundlePriceFact(target, ready with { SaleCapable = false }, quote, request, 2, out _));
        Assert.False(ItemScopeResolver.TryBundlePriceFact(target, ready, null, request, 2, out _));
        foreach (var invalid in new[]
        {
            quote with { Key = key with { BundleRevision = 4 } },
            quote with { SellerPartyId = Guid.NewGuid() },
            quote with { Currency = "EUR" },
            quote with { CurrencyScale = 0 },
            quote with { Market = "US" },
            quote with { Channel = SalesChannel.Direct },
            quote with { CompositionFingerprint = new string('b', 64) },
            quote with { ValidTo = now },
            quote with { ValidFrom = now.AddSeconds(1) },
            quote with { RetiredAt = now },
            quote with { Amount = 19.951m },
            quote with { Amount = 0m }
        })
            Assert.False(ItemScopeResolver.TryBundlePriceFact(target, ready, invalid, request, 2, out _));
    }
}
