using Tooba.BuildingBlocks;
using Tooba.Pricing.Domain.Aggregates;
using Tooba.Pricing.Domain.Enums;
using Xunit;

namespace Tooba.Pricing.Tests.Domain;

public sealed class AuthoredBundlePriceInvariantTests
{
    private readonly Guid bundle = Guid.NewGuid();
    private readonly Guid seller = Guid.NewGuid();
    private readonly Guid actor = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2026, 12, 25, 0, 0, 0, TimeSpan.Zero);

    private AuthoredBundlePrice Create(decimal amount = 1.234m, string currency = "KWD", int scale = 3,
        long revision = 2, string? fingerprint = null) =>
        AuthoredBundlePrice.Create(Guid.NewGuid(), actor, bundle, revision, seller, fingerprint ?? new string('a', 64),
            "IR", PriceChannel.Marketplace, currency, scale, amount, Start, Start.AddDays(1), Start);

    [Fact]
    public void Precise_total_is_independently_authored_and_version_bound()
    {
        var price = Create();
        Assert.Equal(1.234m, price.Amount);
        Assert.Equal(3, price.CurrencyScale);
        Assert.Equal(bundle, price.BundleId);
        Assert.Equal(2L, price.BundleRevision);
        Assert.Equal(seller, price.SellerPartyId);
        Assert.Equal(1L, Create(revision: 1).BundleRevision);
    }

    [Fact]
    public void No_rounding_noncanonical_amount_or_invalid_composition()
    {
        Assert.Throws<SemanticException>(() => Create(1.2345m));
        Assert.Throws<SemanticException>(() => Create(1.23m, "IRR", 0));
        Assert.Throws<SemanticException>(() => Create(1.234m, "KWD", 2));
        Assert.Throws<SemanticException>(() => Create(1000000000000000m));
        Assert.Throws<SemanticException>(() => Create(revision: 0));
        Assert.Throws<SemanticException>(() => Create(fingerprint: "not-a-digest"));
        Assert.Equal(0m, Create(0m, "IRR", 0).Amount);
    }

    [Fact]
    public void Effective_interval_is_half_open_and_retirement_preserves_economics()
    {
        var price = Create();
        Assert.False(price.IsEffectiveAt(Start.AddTicks(-1)));
        Assert.True(price.IsEffectiveAt(Start));
        Assert.False(price.IsEffectiveAt(Start.AddDays(1)));
        var retiringActor = Guid.NewGuid();
        price.Retire(retiringActor, Start.AddHours(1));
        Assert.False(price.IsEffectiveAt(Start.AddHours(2)));
        Assert.Equal(1.234m, price.Amount);
        Assert.Equal(Start.AddDays(1), price.ValidTo);
        Assert.Equal(retiringActor, price.RetiredBy);
        price.Retire(Guid.NewGuid(), Start.AddHours(2));
        Assert.Equal(retiringActor, price.RetiredBy);
    }
}
