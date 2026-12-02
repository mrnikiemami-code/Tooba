using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Payment.Application.Storefront.Models;

namespace Tooba.Payment.Application.Storefront.Queries;

public sealed record ListStorefrontPaymentMethodsQuery : IRequest<Result<StorefrontPaymentMethodsDto>>;

public sealed class ListStorefrontPaymentMethodsHandler(StorefrontPaymentOrchestrator orchestrator)
    : IRequestHandler<ListStorefrontPaymentMethodsQuery, Result<StorefrontPaymentMethodsDto>>
{
    public async Task<Result<StorefrontPaymentMethodsDto>> Handle(
        ListStorefrontPaymentMethodsQuery request, CancellationToken cancellationToken)
    {
        _ = request;
        return Result.Success(await orchestrator.ListPaymentMethodsAsync(cancellationToken));
    }
}

