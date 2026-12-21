using FluentValidation;
using Tooba.Offer.Application.Validation;

namespace Tooba.Offer.Application.Offers.Commands.SetOfferCapability;

/// <summary>Transport validation for <see cref="SetOfferCapabilityCommand"/>.</summary>
public sealed class SetOfferCapabilityCommandValidator : AbstractValidator<SetOfferCapabilityCommand>
{
    /// <summary>Registers primitive-shape rules for the capability command.</summary>
    public SetOfferCapabilityCommandValidator()
    {
        OfferFluentRules.RequireOfferId(this, x => x.OfferId);
        OfferFluentRules.RequireSellerPartyId(this, x => x.SellerPartyId);
    }
}
