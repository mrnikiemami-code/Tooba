using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

public sealed record GetPromotionSelectionEditSessionQuery(PromotionMembershipScope Scope, Guid SessionId)
    : IRequest<Result<PromotionSelectionEditSessionSnapshot>>;

public sealed class GetPromotionSelectionEditSessionQueryHandler(IPromotionConditionMembershipStore store)
    : IRequestHandler<GetPromotionSelectionEditSessionQuery, Result<PromotionSelectionEditSessionSnapshot>>
{
    public Task<Result<PromotionSelectionEditSessionSnapshot>> Handle(GetPromotionSelectionEditSessionQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.GetEditSessionAsync(r.Scope, r.SessionId, token));
}
