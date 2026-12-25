using Xunit;
using Tooba.BuildingBlocks;
using Tooba.Pricing.Domain;
using Tooba.Pricing.Domain.Aggregates;
using Tooba.Pricing.Domain.Enums;
using Tooba.Pricing.Domain.Events;
using Tooba.Pricing.Domain.ValueObjects;

namespace Tooba.Pricing.Tests.Domain;

public sealed class AuthoredPriceInvariantTests
{
    [Fact]
    public void Create_starts_draft_without_tax_or_fx()
    {
        var price = AuthoredPrice.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "IR",
            PriceChannel.Marketplace,
            1000m,
            "IRR",
            DateTimeOffset.Parse("2026-01-01Z"),
            null,
            DateTimeOffset.Parse("2026-01-01Z"));
        Assert.Equal(PriceStatus.Draft, price.Status);
        Assert.Equal(1000m, price.Amount);
        Assert.Equal(PriceQualifierKind.Base, price.QualifierKind);
        Assert.Contains(price.DomainEvents, e => e is PriceCreatedDomainEvent);
    }

    [Theory]
    [InlineData("IRR", "1")]
    [InlineData("USD", "1.23")]
    [InlineData("KWD", "1.234")]
    public void Money_uses_canonical_authored_minor_unit_scale(string currency, string expected)
    {
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            Money.Create(1.234m, currency).Amount);
    }

    [Fact]
    public void Money_rejects_negative_amount()
    {
        Assert.Throws<SemanticException>(() => Money.Create(-1m, "IRR"));
    }

    [Fact]
    public void MarketCode_rejects_empty()
    {
        Assert.Throws<SemanticException>(() => MarketCode.Parse(" "));
    }
}

