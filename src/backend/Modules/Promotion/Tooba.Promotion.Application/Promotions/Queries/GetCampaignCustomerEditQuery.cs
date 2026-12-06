using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

public sealed record GetCampaignCustomerEditQuery(CampaignCustomerEditScope Scope, CampaignCustomerDirectoryGrant Grant, Guid SessionId)
    : IRequest<Result<CampaignCustomerEditSnapshot>>;

public sealed class GetCampaignCustomerEditQueryHandler(ICampaignCustomerEditStore store)
    : IRequestHandler<GetCampaignCustomerEditQuery, Result<CampaignCustomerEditSnapshot>>
{
    public Task<Result<CampaignCustomerEditSnapshot>> Handle(GetCampaignCustomerEditQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.GetAsync(r.Scope, r.Grant, r.SessionId, token));
}
