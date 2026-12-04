using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

public sealed record ReadPromotionSelectionEditPageQuery(PromotionMembershipScope Scope, Guid SessionId,
    Guid? AfterReferenceId, int PageSize) : IRequest<Result<PromotionSelectionEditPage>>;

public sealed class ReadPromotionSelectionEditPageQueryHandler(IPromotionConditionMembershipStore store)
    : IRequestHandler<ReadPromotionSelectionEditPageQuery, Result<PromotionSelectionEditPage>>
{
    public Task<Result<PromotionSelectionEditPage>> Handle(ReadPromotionSelectionEditPageQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ReadEditPageAsync(r.Scope, r.SessionId,
            r.AfterReferenceId, r.PageSize, token));
}
