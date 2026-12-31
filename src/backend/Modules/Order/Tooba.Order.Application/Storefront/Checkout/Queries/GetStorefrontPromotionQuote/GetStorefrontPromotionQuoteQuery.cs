using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Application.Storefront.Services;
using Tooba.Order.Contracts.Storefront;

namespace Tooba.Order.Application.Storefront.Checkout.Queries.GetStorefrontPromotionQuote;

public sealed record GetStorefrontPromotionQuoteQuery(Guid CartId, string? GuestSecret,
    StorefrontPromotionQuoteInput Input) : IRequest<Result<StorefrontPromotionQuoteView>>
{
    public override string ToString() => nameof(GetStorefrontPromotionQuoteQuery);
}

public sealed class GetStorefrontPromotionQuoteHandler(IStorefrontPromotionQuoteDirectory directory,
    IOrderStorefrontActor actor) : IRequestHandler<GetStorefrontPromotionQuoteQuery, Result<StorefrontPromotionQuoteView>>
{
    public async Task<Result<StorefrontPromotionQuoteView>> Handle(GetStorefrontPromotionQuoteQuery request,
        CancellationToken token)
    {
        var result = await StorefrontOrderResult.ExecuteAsync(() => directory.QuotePromotionV2Async(request.CartId,
            actor.BuildCartAccess(request.GuestSecret), request.Input, token), cancellationToken: token);
        return result.IsSuccess ? result.Value : Result.Failure<StorefrontPromotionQuoteView>(result.Errors);
    }
}

