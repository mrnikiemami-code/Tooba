using FluentValidation;
using Tooba.Offer.Application.Validation;
using Tooba.Offer.Contracts.Errors;

namespace Tooba.Offer.Application.Offers.Commands.DeleteOffer;

public sealed class DeleteOfferCommandValidator : AbstractValidator<DeleteOfferCommand>
{
    public DeleteOfferCommandValidator()
    {
        OfferFluentRules.RequireOfferId(this, x => x.OfferId);
        OfferFluentRules.RequireSellerPartyId(this, x => x.SellerPartyId);
        RuleFor(x => x.ExpectedVersion).NotEmpty().WithErrorCode(OfferErrorCodes.DeletionRequestInvalid);
        RuleFor(x => x.OperationId).NotEmpty().WithErrorCode(OfferErrorCodes.DeletionRequestInvalid);
        RuleFor(x => x.ActorUserId).NotEmpty().WithErrorCode(OfferErrorCodes.DeletionRequestInvalid);
    }
}
