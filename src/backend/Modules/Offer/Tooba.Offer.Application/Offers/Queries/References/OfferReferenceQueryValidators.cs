using FluentValidation;
using Tooba.Offer.Application.Validation;

namespace Tooba.Offer.Application.Offers.Queries.References;

/// <summary>Transport validation for <see cref="GetAllowedMarketReferencesQuery"/>.</summary>
public sealed class GetAllowedMarketReferencesQueryValidator : AbstractValidator<GetAllowedMarketReferencesQuery>
{
    /// <summary>Registers primitive-shape rules for the market reference page query.</summary>
    public GetAllowedMarketReferencesQueryValidator()
    {
        RuleFor(x => x.Page)
            .InclusiveBetween(1, 100000)
            .WithErrorCode(OfferValidationCodes.MarketReferencePageRange);
        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 20)
            .WithErrorCode(OfferValidationCodes.MarketReferencePageSizeRange);
        RuleFor(x => x.Search)
            .MaximumLength(200)
            .WithErrorCode(OfferValidationCodes.MarketReferenceSearchShape);
        RuleFor(x => x.IncludeCodes)
            .Must(codes => codes is null
                || (codes.Length is >= 1 and <= 20
                    && codes.All(code => !string.IsNullOrWhiteSpace(code) && code.Length <= 16)))
            .WithErrorCode(OfferValidationCodes.MarketReferenceCodesShape);
    }
}

/// <summary>Transport validation for <see cref="GetOfferReferencesQuery"/>.</summary>
public sealed class GetOfferReferencesQueryValidator : AbstractValidator<GetOfferReferencesQuery>
{
    /// <summary>Registers primitive-shape rules for the offer reference lookup query.</summary>
    public GetOfferReferencesQueryValidator()
    {
        RuleFor(x => x.Ids)
            .NotNull()
            .Must(ids => ids.Length is >= 1 and <= 20 && ids.All(id => id != Guid.Empty))
            .WithErrorCode(OfferValidationCodes.ReferenceIdsShape);
        RuleFor(x => x.Locale)
            .NotEmpty()
            .MaximumLength(16)
            .WithErrorCode(OfferValidationCodes.ReferenceLocaleShape);
    }
}
