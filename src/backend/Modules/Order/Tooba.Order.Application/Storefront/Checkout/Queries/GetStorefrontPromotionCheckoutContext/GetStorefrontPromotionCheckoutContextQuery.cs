using FluentValidation;
using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Application.Storefront.Services;
using Tooba.Order.Application.Validation;
using Tooba.Order.Contracts.Storefront;

namespace Tooba.Order.Application.Storefront.Checkout.Queries.GetStorefrontPromotionCheckoutContext;

public sealed record GetStorefrontPromotionCheckoutContextQuery(Guid CartId, string? GuestSecret)
    : IRequest<Result<StorefrontPromotionCheckoutContext>>
{
    public override string ToString() => nameof(GetStorefrontPromotionCheckoutContextQuery);
}

public sealed class GetStorefrontPromotionCheckoutContextValidator : AbstractValidator<GetStorefrontPromotionCheckoutContextQuery>
{
    public GetStorefrontPromotionCheckoutContextValidator() => OrderFluentRules.RequireCartId(this, x => x.CartId);
}

public sealed class GetStorefrontPromotionCheckoutContextHandler(IStorefrontPromotionCheckoutContextDirectory directory,
    IOrderStorefrontActor actor) : IRequestHandler<GetStorefrontPromotionCheckoutContextQuery, Result<StorefrontPromotionCheckoutContext>>
{
    public async Task<Result<StorefrontPromotionCheckoutContext>> Handle(GetStorefrontPromotionCheckoutContextQuery request,
        CancellationToken token)
    {
        var result = await StorefrontOrderResult.ExecuteAsync(
            () => directory.ReadPromotionCheckoutContextAsync(request.CartId, actor.BuildCartAccess(request.GuestSecret), token),
            cancellationToken: token);
        return result.IsSuccess ? result.Value : Result.Failure<StorefrontPromotionCheckoutContext>(result.Errors);
    }
}
