using FluentValidation;
using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Offer.Application.Validation;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Errors;
using Tooba.Pricing.Contracts.Ports;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Offer.Application.Offers.Queries.GetBundlePrice;

/// <summary>Exact seller-scoped authored bundle price readback, independent of current eligibility.</summary>
public sealed record GetAuthoredBundlePriceQuery(Guid PriceId, Guid SellerPartyId)
    : IRequest<Result<BundleBasePriceQuote>>;

/// <summary>Validates the input shape without querying another module.</summary>
public sealed class GetAuthoredBundlePriceQueryValidator : AbstractValidator<GetAuthoredBundlePriceQuery>
{
    /// <summary>Registers the stable transport validation codes.</summary>
    public GetAuthoredBundlePriceQueryValidator()
    {
        RuleFor(x => x.PriceId).NotEmpty().WithErrorCode(OfferErrorCodes.ReferenceRequestInvalid);
        OfferFluentRules.RequireSellerPartyId(this, x => x.SellerPartyId);
    }
}

internal sealed class GetAuthoredBundlePriceQueryHandler(IBundlePriceLookupGateway prices,
    ICurrentStoreCommerceContext commerce) : IRequestHandler<GetAuthoredBundlePriceQuery, Result<BundleBasePriceQuote>>
{
    public async Task<Result<BundleBasePriceQuote>> Handle(GetAuthoredBundlePriceQuery request, CancellationToken token)
    {
        var context = commerce.Current;
        if (context is null || string.IsNullOrWhiteSpace(context.Market)
            || !Enum.TryParse<SalesChannel>(context.SalesChannel, true, out var channel) || !Enum.IsDefined(channel)
            || !string.Equals(context.SalesChannel, channel.ToString(), StringComparison.OrdinalIgnoreCase))
            return Missing();

        var quote = await prices.ReadAuthoredBundlePriceAsync(new(request.PriceId, request.SellerPartyId,
            context.Market, channel), token);
        if (quote is null || quote.PriceId != request.PriceId || quote.SellerPartyId != request.SellerPartyId
            || quote.Market != context.Market || quote.Channel != channel)
            return Missing();
        return Result.Success(quote);
    }

    private static Result<BundleBasePriceQuote> Missing() =>
        Result.Failure<BundleBasePriceQuote>(new SemanticError(OfferErrorCodes.NotFound));
}
