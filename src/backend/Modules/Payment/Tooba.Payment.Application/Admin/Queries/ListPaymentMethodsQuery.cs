using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Payment.Application.Admin.Models;
using Tooba.Payment.Application.Composition;
using Tooba.Payment.Application.Ports;
using Tooba.Payment.Domain.Aggregates;
using Tooba.Payment.Contracts.Errors;
using Tooba.BuildingBlocks;

namespace Tooba.Payment.Application.Admin.Queries;

/// <summary>Lists centralized payment methods for admin reference management.</summary>
public sealed record ListPaymentMethodsQuery(bool IncludeInactive = true)
    : IRequest<Result<IReadOnlyList<PaymentMethodAdminDto>>>;

/// <summary>Reads the reference list ordered by sort order.</summary>
public sealed class ListPaymentMethodsHandler(IPaymentMethodStore store)
    : IRequestHandler<ListPaymentMethodsQuery, Result<IReadOnlyList<PaymentMethodAdminDto>>>
{
    public Task<Result<IReadOnlyList<PaymentMethodAdminDto>>> Handle(
        ListPaymentMethodsQuery request,
        CancellationToken cancellationToken) =>
        PaymentOperation.ExecuteAsync(async () =>
        {
            var methods = await store.ListAsync(activeOnly: !request.IncludeInactive, cancellationToken).ConfigureAwait(false);
            var rows = new List<PaymentMethodAdminDto>(methods.Count);
            foreach (var method in methods)
            {
                var canDelete = !PaymentMethod.IsSystemCode(method.Code)
                    && !await store.HasDependenciesAsync(method.Code, cancellationToken).ConfigureAwait(false);
                rows.Add(PaymentMethodAdminDto.FromDomain(method, canDelete));
            }

            return (IReadOnlyList<PaymentMethodAdminDto>)rows;
        });
}

/// <summary>Reads one method for the edit form and independent reread.</summary>
public sealed record GetPaymentMethodQuery(Guid PaymentMethodId) : IRequest<Result<PaymentMethodAdminDto>>;

/// <summary>Reads one method.</summary>
public sealed class GetPaymentMethodHandler(IPaymentMethodStore store)
    : IRequestHandler<GetPaymentMethodQuery, Result<PaymentMethodAdminDto>>
{
    public Task<Result<PaymentMethodAdminDto>> Handle(
        GetPaymentMethodQuery request,
        CancellationToken cancellationToken) =>
        PaymentOperation.ExecuteAsync(async () =>
        {
            var method = await store.FindByIdAsync(request.PaymentMethodId, cancellationToken).ConfigureAwait(false)
                ?? throw new SemanticException(new SemanticError(PaymentErrorCodes.MethodNotFound));
            var canDelete = !PaymentMethod.IsSystemCode(method.Code)
                && !await store.HasDependenciesAsync(method.Code, cancellationToken).ConfigureAwait(false);
            return PaymentMethodAdminDto.FromDomain(method, canDelete);
        });
}


