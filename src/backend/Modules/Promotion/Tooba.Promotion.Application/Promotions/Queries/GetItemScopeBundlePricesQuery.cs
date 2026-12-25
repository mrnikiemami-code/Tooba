using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Read complete independently authorized current bundle price facts for the Items preview.</summary>
public sealed record GetItemScopeBundlePricesQuery(PromotionBundlePriceReadRequest Request)
    : IRequest<Result<PromotionBundlePriceReadResult>>;

/// <summary>Read-only, no mutation or reliance on a client price as save authority.</summary>
public sealed class GetItemScopeBundlePricesQueryHandler(IPromotionItemScopeResolver resolver)
    : IRequestHandler<GetItemScopeBundlePricesQuery, Result<PromotionBundlePriceReadResult>>
{
    /// <inheritdoc />
    public Task<Result<PromotionBundlePriceReadResult>> Handle(GetItemScopeBundlePricesQuery request, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => resolver.ReadBundlePricesAsync(request.Request, token));
}
