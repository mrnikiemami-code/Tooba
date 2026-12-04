using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

public sealed record ProbePromotionSelectionEditQuery(PromotionMembershipScope Scope, Guid SessionId, Guid[] Ids)
    : IRequest<Result<IReadOnlyList<Guid>>>;

public sealed class ProbePromotionSelectionEditQueryHandler(IPromotionConditionMembershipStore store)
    : IRequestHandler<ProbePromotionSelectionEditQuery, Result<IReadOnlyList<Guid>>>
{
    public Task<Result<IReadOnlyList<Guid>>> Handle(ProbePromotionSelectionEditQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ProbeEditAsync(r.Scope, r.SessionId, r.Ids, token));
}
