using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

public sealed record BeginCampaignCustomerEditCommand(CampaignCustomerEditScope Scope, CampaignCustomerDirectoryGrant Grant, Guid RequestId, string Side, Guid CriterionId, long ExpectedCampaignRevision, long ExpectedSetRevision, bool AllowDraftCriterion = false)
    : IRequest<Result<CampaignCustomerEditSnapshot>>;

public sealed class BeginCampaignCustomerEditCommandHandler(ICampaignCustomerEditStore store)
    : IRequestHandler<BeginCampaignCustomerEditCommand, Result<CampaignCustomerEditSnapshot>>
{
    public Task<Result<CampaignCustomerEditSnapshot>> Handle(BeginCampaignCustomerEditCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.BeginAsync(r.Scope, r.Grant, r.RequestId, r.Side, r.CriterionId, r.ExpectedCampaignRevision, r.ExpectedSetRevision, token, r.AllowDraftCriterion));
}
