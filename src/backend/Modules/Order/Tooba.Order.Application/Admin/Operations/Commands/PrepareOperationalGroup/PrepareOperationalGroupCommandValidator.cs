using FluentValidation;
using Tooba.Order.Application.Validation;

namespace Tooba.Order.Application.Admin.Operations.Commands.PrepareOperationalGroup;

/// <summary>Validates the shared transport envelope before preparing an operational group.</summary>
public sealed class PrepareOperationalGroupCommandValidator : AbstractValidator<PrepareOperationalGroupCommand>
{
    public PrepareOperationalGroupCommandValidator()
    {
        OrderFluentRules.RequireAdminOperationEnvelope(
            this,
            x => x.CheckoutId,
            x => x.ActorUserId,
            x => x.Request);
    }
}
