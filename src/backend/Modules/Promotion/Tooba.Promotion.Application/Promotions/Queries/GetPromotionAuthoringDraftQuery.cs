using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Independent read of the current working draft identity.</summary>
public sealed record GetPromotionAuthoringDraftQuery(PromotionMembershipScope Scope)
    : IRequest<Result<PromotionAuthoringDraft>>;

public sealed class GetPromotionAuthoringDraftQueryHandler(IPromotionAuthoringDraftStore store)
    : IRequestHandler<GetPromotionAuthoringDraftQuery, Result<PromotionAuthoringDraft>>
{
    public Task<Result<PromotionAuthoringDraft>> Handle(GetPromotionAuthoringDraftQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.GetAsync(r.Scope, token));
}
