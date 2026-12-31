using FluentValidation;
using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Application.Storefront.Services;

namespace Tooba.Order.Application.Storefront.Checkout.Commands.StartStorefrontPayment;

/// <summary>Single public final-click command; the actor is supplied by the trusted endpoint.</summary>
public sealed record StartStorefrontPaymentCommand(StorefrontStartPaymentRequest Request)
    : IRequest<Result<StorefrontStartPaymentResult>>;

/// <summary>Routes both legacy and explicitly versioned final-click through the Order use case.</summary>
public sealed class StartStorefrontPaymentHandler(StorefrontStartPaymentComposer composer)
    : IRequestHandler<StartStorefrontPaymentCommand, Result<StorefrontStartPaymentResult>>
{
    public Task<Result<StorefrontStartPaymentResult>> Handle(StartStorefrontPaymentCommand command,
        CancellationToken token) => StorefrontOrderResult.ExecuteAsync(() => composer.StartPaymentAsync(command.Request, token));
}

/// <summary>Only request-shape checks for V2. Authority, price revalidation and replay remain in the use case.</summary>
public sealed class StartStorefrontPaymentCommandValidator : AbstractValidator<StartStorefrontPaymentCommand>
{
    public StartStorefrontPaymentCommandValidator()
    {
        RuleFor(x => x.Request).NotNull().WithErrorCode("checkout.rejected");
        When(x => x.Request is not null &&
            ((x.Request.PromotionQuoteVersion ?? 0) != 0 || x.Request.PromotionAcceptance is not null || x.Request.PromotionRecoveryOnly), () =>
        {
            RuleFor(x => x.Request.PromotionQuoteVersion).Equal(2).WithErrorCode("checkout.rejected");
            RuleFor(x => x.Request.PromotionAcceptance).NotNull().WithErrorCode("checkout.rejected");
            RuleFor(x => x.Request.ExpectedSelectionRevision)
                .Must(v => v is not null && StorefrontPromotionQuoteInput.ValidShippingRevision(v))
                .WithErrorCode("checkout.version.conflict");
            RuleFor(x => x.Request.CouponCode).Must(string.IsNullOrWhiteSpace).WithErrorCode("checkout.rejected");
            When(x => x.Request.PromotionAcceptance is not null, () =>
            {
                RuleFor(x => x.Request.PromotionAcceptance!.GiftSelections)
                    .Must(StorefrontPromotionQuoteInput.ValidGiftSelections).WithErrorCode("checkout.rejected");
            });
        });
    }
}
