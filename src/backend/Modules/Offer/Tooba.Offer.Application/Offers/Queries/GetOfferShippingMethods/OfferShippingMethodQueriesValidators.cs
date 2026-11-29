using FluentValidation;
using Tooba.Offer.Application.Validation;
using Tooba.Offer.Contracts.Dtos;

namespace Tooba.Offer.Application.Offers.Queries.GetOfferShippingMethods;

/// <summary>Transport shape; owner and eligibility remain in the handler.</summary>
public sealed class GetOfferShippingMethodsQueryValidator : AbstractValidator<GetOfferShippingMethodsQuery>
{
    public GetOfferShippingMethodsQueryValidator()
    {
        OfferFluentRules.RequireOfferId(this, x => x.OfferId);
        RuleFor(x => x.Page).InclusiveBetween(1, 100_000).WithErrorCode(OfferValidationCodes.HistoryPageMin);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithErrorCode(OfferValidationCodes.HistoryPageSizeRange);
    }
}

public sealed class ListOfferShippingMethodOptionsQueryValidator : AbstractValidator<ListOfferShippingMethodOptionsQuery>
{
    public ListOfferShippingMethodOptionsQueryValidator()
    {
        RuleFor(x => x.Page).InclusiveBetween(1, 100_000).WithErrorCode(OfferValidationCodes.HistoryPageMin);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithErrorCode(OfferValidationCodes.HistoryPageSizeRange);
        RuleFor(x => x.Responsibility)
            .Must(value => value is null || value is OfferFulfillmentResponsibility.Seller or OfferFulfillmentResponsibility.Platform)
            .WithErrorCode(OfferValidationCodes.FulfillmentResponsibilityShape);
        RuleFor(x => x.ShippingTypeId).Must(value => value is null || value != Guid.Empty)
            .WithErrorCode(OfferValidationCodes.FulfillmentShippingTypeIdShape);
        RuleForEach(x => x.IncludeIds).NotEmpty().WithErrorCode(OfferValidationCodes.ShippingMethodIdShape);
    }
}
