using FluentValidation;
using Tooba.Order.Application.Validation;
using Tooba.Order.Application.Checkout.Contracts;

namespace Tooba.Order.Application.Storefront.Checkout.Queries.GetStorefrontPromotionQuote;

public sealed class GetStorefrontPromotionQuoteQueryValidator : AbstractValidator<GetStorefrontPromotionQuoteQuery>
{
    public GetStorefrontPromotionQuoteQueryValidator()
    {
        OrderFluentRules.RequireCartId(this, x => x.CartId);
        RuleFor(x => x.Input).NotNull().WithErrorCode("checkout.rejected");
        When(x => x.Input is not null, () =>
        {
            RuleFor(x => x.Input.ExpectedCartVersion).GreaterThanOrEqualTo(0).WithErrorCode("checkout.version.conflict");
            RuleFor(x => x.Input.PaymentMethodId).Must(x => x != Guid.Empty).WithErrorCode("payment.rejected");
            RuleFor(x => x.Input.ProtectedCouponReference).Must(x => x != Guid.Empty).WithErrorCode("checkout.rejected");
            RuleFor(x => x.Input.ShippingSelectionRevision).Must(StorefrontPromotionQuoteInput.ValidShippingRevision)
                .WithErrorCode("checkout.version.conflict");
            RuleFor(x => x.Input.GiftSelections).Must(StorefrontPromotionQuoteInput.ValidGiftSelections)
                .WithErrorCode("checkout.rejected");
        });
    }
}
