using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

public sealed record ConfirmCampaignCustomerEditCommand(CampaignCustomerEditScope Scope, CampaignCustomerDirectoryGrant Grant, Guid SessionId, long ExpectedRevision)
    : IRequest<Result<CampaignCustomerEditSnapshot>>;

public sealed class ConfirmCampaignCustomerEditCommandHandler(ICampaignCustomerEditStore store)
    : IRequestHandler<ConfirmCampaignCustomerEditCommand, Result<CampaignCustomerEditSnapshot>>
{
    public Task<Result<CampaignCustomerEditSnapshot>> Handle(ConfirmCampaignCustomerEditCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ConfirmAsync(r.Scope, r.Grant, r.SessionId, r.ExpectedRevision, token));
}
