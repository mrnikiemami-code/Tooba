using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Application.Storefront.Models;
using Tooba.Order.Application.Storefront.Services;

namespace Tooba.Order.Application.Storefront.Shipping.Commands.SaveStorefrontShippingSelection;

public sealed record SaveStorefrontShippingSelectionCommand(
    StorefrontShippingSelectionRequest Body,
    string? GuestSecret) : IRequest<Result<StorefrontShippingDraftView>>;

public sealed class SaveStorefrontShippingSelectionHandler(StorefrontShippingService shipping,
    Microsoft.Extensions.Options.IOptions<StorefrontPromotionCheckoutOptions>? promotionMode = null)
    : IRequestHandler<SaveStorefrontShippingSelectionCommand, Result<StorefrontShippingDraftView>>
{
    public Task<Result<StorefrontShippingDraftView>> Handle(SaveStorefrontShippingSelectionCommand request, CancellationToken cancellationToken)
    {
        var mode = promotionMode?.Value ?? new StorefrontPromotionCheckoutOptions();
        if ((!mode.AllowsLegacy && (!mode.UsesV2 || !string.IsNullOrWhiteSpace(request.Body.CouponCode)
            || request.Body.CapturedGroups is not { Count: > 0 }))
            || (request.Body.PromotionInput is { } intent && (!mode.UsesV2 || !intent.HasValidSelections()
                || intent.PaymentMethodId is null || intent.ExpectedCartVersion != request.Body.ExpectedCartVersion
                || intent.ShippingSelectionRevision is null || intent.ShippingSelectionRevision != request.Body.ExpectedSelectionRevision)))
            return StorefrontOrderResult.ExecuteAsync<StorefrontShippingDraftView>(
                () => throw new StorefrontOrderException("checkout.rejected"));
        return StorefrontOrderResult.ExecuteAsync(() => shipping.SaveSelectionAsync(request.Body, request.GuestSecret, cancellationToken));
    }
}
