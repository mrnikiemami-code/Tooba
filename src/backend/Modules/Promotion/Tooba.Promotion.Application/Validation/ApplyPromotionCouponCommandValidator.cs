using FluentValidation;
using Tooba.Promotion.Application.Promotions.Commands;

namespace Tooba.Promotion.Application.Validation;

/// <summary>Validate only the locator at transport. The protected owner must account for malformed,
/// empty and unknown codes at the approved shared rate boundary, before code-key lookup.</summary>
public sealed class ApplyPromotionCouponCommandValidator : AbstractValidator<ApplyPromotionCouponCommand>
{
    public ApplyPromotionCouponCommandValidator()
    {
        RuleFor(x => x.CartId).NotEmpty().WithErrorCode(PromotionValidationCodes.CartIdRequired);
        RuleFor(x => x.ExpectedCartVersion).GreaterThan(0).WithErrorCode(PromotionValidationCodes.CartVersionInvalid);
    }
}
