using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

public sealed record CancelCampaignCustomerEditCommand(CampaignCustomerEditScope Scope, CampaignCustomerDirectoryGrant Grant, Guid SessionId, long ExpectedRevision)
    : IRequest<Result<CampaignCustomerEditSnapshot>>;

public sealed class CancelCampaignCustomerEditCommandHandler(ICampaignCustomerEditStore store)
    : IRequestHandler<CancelCampaignCustomerEditCommand, Result<CampaignCustomerEditSnapshot>>
{
    public Task<Result<CampaignCustomerEditSnapshot>> Handle(CancelCampaignCustomerEditCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.CancelAsync(r.Scope, r.Grant, r.SessionId, r.ExpectedRevision, token));
}
