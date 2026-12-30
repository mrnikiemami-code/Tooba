using FluentValidation;
using Tooba.Order.Application.Validation;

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
            RuleFor(x => x.Input.ShippingSelectionRevision).Must(x => x is null ||
                (long.TryParse(x, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
                    out var revision) && revision > 0)).WithErrorCode("checkout.version.conflict");
            RuleFor(x => x.Input.GiftSelections).Must(x => x is null || (x.Count <= 40
                && x.All(g => g is not null && g.CampaignId != Guid.Empty && g.RevisionId != Guid.Empty
                    && g.BenefitId != Guid.Empty && g.RowId != Guid.Empty && g.EffectiveCommitmentId != Guid.Empty
                    && !string.IsNullOrWhiteSpace(g.TermsFingerprint) && g.TermsFingerprint.Length <= 128
                    && (g.CompositionFingerprint == null || g.CompositionFingerprint.Length <= 128))
                && x.Distinct().Count() == x.Count)).WithErrorCode("checkout.rejected");
        });
    }
}
