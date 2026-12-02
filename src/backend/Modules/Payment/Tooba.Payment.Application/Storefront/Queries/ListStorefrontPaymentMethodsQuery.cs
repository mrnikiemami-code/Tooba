using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Localization.Contracts.Ports;
using Tooba.Payment.Application.Composition;
using Tooba.Payment.Application.Storefront.Models;

namespace Tooba.Payment.Application.Storefront.Queries;

public sealed record ListStorefrontPaymentMethodsQuery(string? Culture = null) : IRequest<Result<StorefrontPaymentMethodsDto>>;

public sealed class ListStorefrontPaymentMethodsHandler(StorefrontPaymentOrchestrator orchestrator, ILanguageLookup languages)
    : IRequestHandler<ListStorefrontPaymentMethodsQuery, Result<StorefrontPaymentMethodsDto>>
{
    public Task<Result<StorefrontPaymentMethodsDto>> Handle(
        ListStorefrontPaymentMethodsQuery request, CancellationToken cancellationToken) =>
        PaymentOperation.ExecuteAsync(async () =>
        {
            var active = (await languages.ListAsync(cancellationToken)).Where(row => row.IsActive == true).ToArray();
            var requested = active.FirstOrDefault(row =>
                string.Equals(row.Culture, request.Culture, StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.Code, request.Culture, StringComparison.OrdinalIgnoreCase));
            var fallback = active.FirstOrDefault(row => row.IsDefault);
            return await orchestrator.ListPaymentMethodsAsync(cancellationToken, requested?.LanguageId, fallback?.LanguageId, requested?.Culture ?? fallback?.Culture);
        });
}
