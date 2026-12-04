using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Independent campaign metadata read.</summary>
public sealed record GetPromotionCampaignDraftQuery(PromotionCampaignScope Scope)
    : IRequest<Result<PromotionCampaignDraft>>;

public sealed class GetPromotionCampaignDraftQueryHandler(IPromotionCampaignDraftStore store)
    : IRequestHandler<GetPromotionCampaignDraftQuery, Result<PromotionCampaignDraft>>
{
    public Task<Result<PromotionCampaignDraft>> Handle(GetPromotionCampaignDraftQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.GetAsync(r.Scope, token));
}
