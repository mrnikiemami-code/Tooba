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

/// <summary>Updates mutable payment-method data; the stable code is immutable.</summary>
public sealed record UpdatePaymentMethodCommand(
    Guid PaymentMethodId,
    string Name,
    string? AccountingCode,
    string MethodType,
    bool IsActive,
    int SortOrder,
    IReadOnlyList<PaymentMethodTranslationInput> Translations,
    DateTimeOffset? ExpectedUpdatedAt = null)
    : IRequest<Result<PaymentMethodAdminDto>>;

/// <summary>Updates an existing method.</summary>
public sealed class UpdatePaymentMethodHandler(IPaymentMethodStore store, IClock clock, IIdGenerator ids, ILanguageLookup languages)
    : IRequestHandler<UpdatePaymentMethodCommand, Result<PaymentMethodAdminDto>>
{
    public Task<Result<PaymentMethodAdminDto>> Handle(
        UpdatePaymentMethodCommand request,
        CancellationToken cancellationToken) =>
        PaymentOperation.ExecuteAsync(async () =>
        {
            var method = await store.FindByIdAsync(request.PaymentMethodId, cancellationToken).ConfigureAwait(false)
                ?? throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodNotFound));
            if (request.ExpectedUpdatedAt is null || request.ExpectedUpdatedAt.Value != method.UpdatedAt)
                throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodConcurrencyConflict));
            await PaymentMethodTranslationPolicy.EnsureKnownAsync(languages, request.Translations, cancellationToken);
            var canDelete = await PaymentMethodDeletionPolicy.CanDeleteAsync(store, method, cancellationToken).ConfigureAwait(false);
            method.Update(
                request.Name,
                request.AccountingCode,
                PaymentMethodTypeParser.Parse(request.MethodType),
                request.IsActive,
                request.SortOrder,
                request.Translations.Select(x => (ids.NewId(), x.LanguageId, x.Name)).ToArray(),
                clock.UtcNow);
            await store.SaveAsync(cancellationToken).ConfigureAwait(false);
            return PaymentMethodAdminDto.FromDomain(method, canDelete);
        });
}

/// <summary>Deletes a dependency-free method; otherwise deactivation is required.</summary>
public sealed record DeletePaymentMethodCommand(Guid PaymentMethodId, DateTimeOffset? ExpectedUpdatedAt = null) : IRequest<Result>;

/// <summary>Deletes one reference row.</summary>
public sealed class DeletePaymentMethodHandler(IPaymentMethodStore store)
    : IRequestHandler<DeletePaymentMethodCommand, Result>
{
    public Task<Result> Handle(DeletePaymentMethodCommand request, CancellationToken cancellationToken) =>
        PaymentOperation.ExecuteAsync(async () =>
        {
            var method = await store.FindByIdAsync(request.PaymentMethodId, cancellationToken).ConfigureAwait(false)
                ?? throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodNotFound));
            if (PaymentMethod.IsSystemCode(method.Code))
            {
                throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodSystemProtected));
            }

            if (request.ExpectedUpdatedAt is null || request.ExpectedUpdatedAt.Value != method.UpdatedAt)
                throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodConcurrencyConflict));

            if (await store.HasDependenciesAsync(method.Code, cancellationToken).ConfigureAwait(false))
            {
                throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodHasDependencies));
            }

            store.Remove(method);
            await store.SaveAsync(cancellationToken).ConfigureAwait(false);
        });
}



