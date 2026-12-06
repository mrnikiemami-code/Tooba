using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Independent committed reference/count/revisions for a direct campaign criterion.</summary>
public sealed record InspectCampaignCustomerCommittedSelectionQuery(CampaignCustomerEditScope Scope,
    CampaignCustomerDirectoryGrant Grant, string Side, Guid CriterionId)
    : IRequest<Result<CampaignCustomerCommittedSelection>>;

public sealed class InspectCampaignCustomerCommittedSelectionQueryHandler(ICampaignCustomerEditStore store)
    : IRequestHandler<InspectCampaignCustomerCommittedSelectionQuery, Result<CampaignCustomerCommittedSelection>>
{
    public Task<Result<CampaignCustomerCommittedSelection>> Handle(InspectCampaignCustomerCommittedSelectionQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.InspectCommittedSelectionAsync(r.Scope, r.Grant, r.Side, r.CriterionId, token));
}
