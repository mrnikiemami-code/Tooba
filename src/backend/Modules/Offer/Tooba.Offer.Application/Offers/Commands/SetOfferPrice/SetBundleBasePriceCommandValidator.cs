using FluentValidation;
using Tooba.Offer.Application.Validation;
using Tooba.Offer.Contracts.Errors;

namespace Tooba.Offer.Application.Offers.Commands.SetOfferPrice;

/// <summary>Primitive request shape; Pricing owns registry, interval and exact price admission.</summary>
public sealed class SetBundleBasePriceCommandValidator : AbstractValidator<SetBundleBasePriceCommand>
{
    /// <summary>Registers stable machine-code validation for the seller bundle price write.</summary>
    public SetBundleBasePriceCommandValidator()
    {
        RuleFor(x => x.BundleId).NotEmpty().WithErrorCode(OfferErrorCodes.ReferenceRequestInvalid);
        RuleFor(x => x.BundleRevision).GreaterThanOrEqualTo(1L).WithErrorCode(OfferErrorCodes.ReferenceRequestInvalid);
        OfferFluentRules.RequireSellerPartyId(this, x => x.SellerPartyId);
        RuleFor(x => x.ActorUserId).NotEmpty().WithErrorCode(OfferErrorCodes.ReferenceRequestInvalid);
        RuleFor(x => x.OperationId).NotEmpty().WithErrorCode(OfferErrorCodes.ReferenceRequestInvalid);
        RuleFor(x => x.Currency).Must(code => code is { Length: 3 } && code.All(c => c is >= 'A' and <= 'Z'))
            .WithErrorCode(OfferValidationCodes.CurrencyShape);
        RuleFor(x => x.Amount).GreaterThanOrEqualTo(0m).WithErrorCode(OfferValidationCodes.AmountMin);
        RuleFor(x => x.ValidFrom).NotEmpty().WithErrorCode(OfferErrorCodes.ReferenceRequestInvalid);
    }
}

/// <summary>Primitive request shape for retiring a seller-owned bundle price.</summary>
public sealed class RetireBundleBasePriceCommandValidator : AbstractValidator<RetireBundleBasePriceCommand>
{
    /// <summary>Registers the stable transport validation codes.</summary>
    public RetireBundleBasePriceCommandValidator()
    {
        RuleFor(x => x.PriceId).NotEmpty().WithErrorCode(OfferErrorCodes.ReferenceRequestInvalid);
        OfferFluentRules.RequireSellerPartyId(this, x => x.SellerPartyId);
        RuleFor(x => x.ActorUserId).NotEmpty().WithErrorCode(OfferErrorCodes.ReferenceRequestInvalid);
    }
}
