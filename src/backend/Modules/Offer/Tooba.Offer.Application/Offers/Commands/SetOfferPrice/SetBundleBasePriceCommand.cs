using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Errors;
using Tooba.Pricing.Contracts.Ports;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Offer.Application.Offers.Commands.SetOfferPrice;

/// <summary>Authorized seller writes an independent base price for an exact Catalog bundle revision.</summary>
public sealed record SetBundleBasePriceCommand(Guid BundleId, long BundleRevision, Guid SellerPartyId,
    Guid ActorUserId, Guid OperationId, string Currency, decimal Amount, DateTimeOffset ValidFrom,
    DateTimeOffset? ValidTo) : IRequest<Result<BundleBasePriceQuote>>;

/// <summary>Authorized seller retires a price identity; Pricing checks owner, market and channel.</summary>
public sealed record RetireBundleBasePriceCommand(Guid PriceId, Guid SellerPartyId, Guid ActorUserId)
    : IRequest<Result<BundleBasePriceQuote>>;

internal sealed class SetBundleBasePriceCommandHandler(IBundlePriceDirectory prices, ICurrentStoreCommerceContext commerce)
    : IRequestHandler<SetBundleBasePriceCommand, Result<BundleBasePriceQuote>>,
      IRequestHandler<RetireBundleBasePriceCommand, Result<BundleBasePriceQuote>>
{
    public async Task<Result<BundleBasePriceQuote>> Handle(SetBundleBasePriceCommand request, CancellationToken token)
    {
        var context = commerce.Current;
        if (context is null || string.IsNullOrWhiteSpace(context.Market)
            || !Enum.TryParse<SalesChannel>(context.SalesChannel, true, out var channel) || !Enum.IsDefined(channel)
            || !string.Equals(context.SalesChannel, channel.ToString(), StringComparison.OrdinalIgnoreCase))
            return Result.Failure<BundleBasePriceQuote>(new SemanticError(OfferErrorCodes.NotFound));
        return Result.Success(await prices.AuthorAsync(new(request.OperationId, request.ActorUserId,
            new(request.BundleId, request.BundleRevision), request.SellerPartyId, context.Market, channel,
            request.Currency, request.Amount, request.ValidFrom, request.ValidTo), token));
    }

    public async Task<Result<BundleBasePriceQuote>> Handle(RetireBundleBasePriceCommand request, CancellationToken token)
    {
        var context = commerce.Current;
        if (context is null || string.IsNullOrWhiteSpace(context.Market)
            || !Enum.TryParse<SalesChannel>(context.SalesChannel, true, out var channel) || !Enum.IsDefined(channel)
            || !string.Equals(context.SalesChannel, channel.ToString(), StringComparison.OrdinalIgnoreCase))
            return Result.Failure<BundleBasePriceQuote>(new SemanticError(OfferErrorCodes.NotFound));
        return Result.Success(await prices.RetireAsync(new(request.PriceId, request.ActorUserId,
            request.SellerPartyId, context.Market, channel), token));
    }
}
