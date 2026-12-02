using MediatR;
using Tooba.Localization.Contracts.Ports;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Payment.Application.Admin.Models;
using Tooba.Payment.Application.Composition;
using Tooba.Payment.Application.Ports;
using Tooba.Payment.Contracts.Errors;
using Tooba.Payment.Domain.Aggregates;

namespace Tooba.Payment.Application.Admin.Commands;

/// <summary>Creates a centralized payment-method reference row.</summary>
public sealed record CreatePaymentMethodCommand(
    string Code,
    string Name,
    string? AccountingCode,
    string MethodType,
    bool IsActive,
    int SortOrder,
    IReadOnlyList<PaymentMethodTranslationInput> Translations)
    : IRequest<Result<PaymentMethodAdminDto>>;

/// <summary>Creates a method without granting execution capability.</summary>
public sealed class CreatePaymentMethodHandler(IPaymentMethodStore store, IClock clock, IIdGenerator ids, ILanguageLookup languages)
    : IRequestHandler<CreatePaymentMethodCommand, Result<PaymentMethodAdminDto>>
{
    public Task<Result<PaymentMethodAdminDto>> Handle(
        CreatePaymentMethodCommand request,
        CancellationToken cancellationToken) =>
        PaymentOperation.ExecuteAsync(async () =>
        {
            if (await store.CodeExistsAsync(request.Code, null, cancellationToken).ConfigureAwait(false))
            {
                throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodCodeDuplicate));
            }

            await PaymentMethodTranslationPolicy.EnsureKnownAsync(languages, request.Translations, cancellationToken);
            var method = PaymentMethod.Create(
                request.Code,
                request.Name,
                request.AccountingCode,
                PaymentMethodTypeParser.Parse(request.MethodType),
                request.IsActive,
                request.SortOrder,
                request.Translations.Select(x => (ids.NewId(), x.LanguageId, x.Name)).ToArray(),
                clock.UtcNow,
                ids.NewId());
            var canDelete = await PaymentMethodDeletionPolicy.CanDeleteAsync(store, method, cancellationToken).ConfigureAwait(false);
            store.Add(method);
            await store.SaveAsync(cancellationToken).ConfigureAwait(false);
            return PaymentMethodAdminDto.FromDomain(method, canDelete);
        });
}


