using FluentValidation;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Validation;

public sealed class QuotePromotionCartQueryValidator : AbstractValidator<QuotePromotionCartQuery>
{
    public QuotePromotionCartQueryValidator()
    {
        RuleFor(x => x.Input).Must(x => x is not null && x.CartId != Guid.Empty && x.ExpectedCartVersion > 0
            && PromotionCheckoutV2Validation.ValidPayment(x.Payment) && x.ShippingSelectionRevision is not <= 0
            && x.ProtectedCouponReference != Guid.Empty && x.GuestSecret is not { Length: > 256 })
            .WithErrorCode(PromotionErrorCodes.CheckoutV2Invalid);
    }
}
