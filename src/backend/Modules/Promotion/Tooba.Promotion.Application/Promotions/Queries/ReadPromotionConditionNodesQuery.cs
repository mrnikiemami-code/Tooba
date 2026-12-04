using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Reads one branch page without traversing the tree or loading membership rows.</summary>
public sealed record ReadPromotionConditionNodesQuery(PromotionMembershipScope Scope, Guid VersionId,
    Guid ParentId, int Page, int PageSize) : IRequest<Result<PromotionConditionNodePage>>;

public sealed class ReadPromotionConditionNodesQueryHandler(IPromotionConditionTreeStore store)
    : IRequestHandler<ReadPromotionConditionNodesQuery, Result<PromotionConditionNodePage>>
{
    public Task<Result<PromotionConditionNodePage>> Handle(ReadPromotionConditionNodesQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ReadChildrenAsync(r.Scope, r.VersionId, r.ParentId, r.Page, r.PageSize, token));
}
