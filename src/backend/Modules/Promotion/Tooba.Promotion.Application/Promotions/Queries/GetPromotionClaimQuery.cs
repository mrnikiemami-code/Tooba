using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Read-only exact recovery; no implicit repair or terminal transition.</summary>
public sealed record GetPromotionClaimQuery(GetPromotionClaimRequest Input)
    : IRequest<Result<PromotionClaimReadResult>>
{
    public override string ToString() => nameof(GetPromotionClaimQuery);
}

public sealed class GetPromotionClaimQueryHandler(IPromotionTerminalClaimOperations operation)
    : IRequestHandler<GetPromotionClaimQuery, Result<PromotionClaimReadResult>>
{
    public Task<Result<PromotionClaimReadResult>> Handle(GetPromotionClaimQuery request, CancellationToken token) =>
        operation.GetAsync(request.Input, token);
}
