using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Tooba.BuildingBlocks;
using Tooba.Offer.Application.Offers.Commands.SetOfferPrice;
using Tooba.Offer.Application.Offers.Queries.GetBundlePrice;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Errors;
using Tooba.Pricing.Contracts.Ports;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Offer.Tests.Application;

public sealed class BundlePriceReadbackTests
{
    [Fact]
    public async Task Query_uses_trusted_context_and_does_not_return_foreign_or_mismatched_price()
    {
        var seller = Guid.NewGuid();
        var priceId = Guid.NewGuid();
        var quote = new BundleBasePriceQuote(priceId, new(Guid.NewGuid(), 4), seller, "IR",
            SalesChannel.Marketplace, "KWD", 3, 3.456m, new string('a', 64),
            DateTimeOffset.Parse("2027-01-01T00:00:00Z"), null, null);
        var reader = new PriceReader { Quote = quote };
        var commerce = new Commerce { Current = new("IR", "USD", "Marketplace") };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddToobaCqrsFoundation(typeof(GetAuthoredBundlePriceQuery).Assembly);
        services.AddSingleton<IBundlePriceLookupGateway>(reader);
        services.AddSingleton<ICurrentStoreCommerceContext>(commerce);
        using var provider = services.BuildServiceProvider();
        var sender = provider.GetRequiredService<ISender>();
        var result = await sender.Send(new GetAuthoredBundlePriceQuery(priceId, seller));
        Assert.True(result.IsSuccess);
        Assert.Equal(quote, result.Value);
        Assert.Equal(new AuthoredBundlePriceRead(priceId, seller, "IR", SalesChannel.Marketplace), reader.Last);
        var foreign = await sender.Send(new GetAuthoredBundlePriceQuery(priceId, Guid.NewGuid()));
        Assert.True(foreign.IsFailure);
        Assert.Equal(OfferErrorCodes.NotFound, foreign.FirstError.Code);
        reader.Quote = quote with { PriceId = Guid.NewGuid() };
        Assert.True((await sender.Send(new GetAuthoredBundlePriceQuery(priceId, seller))).IsFailure);
        reader.Quote = quote with { Market = "OTHER" };
        Assert.True((await sender.Send(new GetAuthoredBundlePriceQuery(priceId, seller))).IsFailure);
        var calls = reader.Calls;
        commerce.Current = new("IR", "USD", "1");
        Assert.True((await sender.Send(new GetAuthoredBundlePriceQuery(priceId, seller))).IsFailure);
        commerce.Current = null;
        Assert.True((await sender.Send(new GetAuthoredBundlePriceQuery(priceId, seller))).IsFailure);
        Assert.Equal(calls, reader.Calls);
    }

    [Fact]
    public void Author_retire_and_read_transport_shape_are_validated()
    {
        var seller = Guid.NewGuid();
        var priceId = Guid.NewGuid();
        var command = new SetBundleBasePriceCommand(Guid.NewGuid(), 2, seller, Guid.NewGuid(), priceId,
            "KWD", 0m, DateTimeOffset.Parse("2027-01-01T00:00:00Z"), null);
        var author = new SetBundleBasePriceCommandValidator();
        Assert.True(author.Validate(command).IsValid);
        Assert.False(author.Validate(command with { BundleRevision = 0 }).IsValid);
        Assert.False(author.Validate(command with { BundleId = Guid.Empty }).IsValid);
        Assert.False(author.Validate(command with { OperationId = Guid.Empty }).IsValid);
        Assert.False(author.Validate(command with { Currency = "kwd" }).IsValid);
        Assert.False(author.Validate(command with { Amount = -1m }).IsValid);
        Assert.False(author.Validate(command with { ValidFrom = default }).IsValid);
        Assert.False(new RetireBundleBasePriceCommandValidator().Validate(new RetireBundleBasePriceCommand(priceId, seller, Guid.Empty)).IsValid);
        Assert.False(new GetAuthoredBundlePriceQueryValidator().Validate(new GetAuthoredBundlePriceQuery(Guid.Empty, seller)).IsValid);
    }

    private sealed class Commerce : ICurrentStoreCommerceContext
    {
        public StoreCommerceContext? Current { get; set; }
    }

    private sealed class PriceReader : IBundlePriceLookupGateway
    {
        public BundleBasePriceQuote? Quote { get; set; }
        public AuthoredBundlePriceRead? Last { get; private set; }
        public int Calls { get; private set; }

        public Task<BundleBasePriceQuote?> ReadAuthoredBundlePriceAsync(AuthoredBundlePriceRead request, CancellationToken token)
        {
            Calls++;
            Last = request;
            return Task.FromResult(Quote);
        }

        public Task<IReadOnlyDictionary<BundleRevisionKey, BundleBasePriceQuote>> ResolveBundlePricesBatchAsync(
            BundlePriceResolution request, CancellationToken token) => throw new NotSupportedException();
    }
}
