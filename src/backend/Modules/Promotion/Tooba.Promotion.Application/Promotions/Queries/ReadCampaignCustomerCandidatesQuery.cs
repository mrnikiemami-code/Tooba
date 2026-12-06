using MediatR;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>One authorized customer page at a specific edit revision.</summary>
public sealed record ReadCampaignCustomerCandidatesQuery(CampaignCustomerEditScope Scope, CampaignCustomerDirectoryGrant Grant,
    Guid SessionId, long ExpectedRevision, GridQueryRequest Query) : IRequest<Result<CampaignCustomerDirectoryPage>>;

public sealed class ReadCampaignCustomerCandidatesQueryHandler(ICampaignCustomerEditStore store)
    : IRequestHandler<ReadCampaignCustomerCandidatesQuery, Result<CampaignCustomerDirectoryPage>>
{
    public Task<Result<CampaignCustomerDirectoryPage>> Handle(ReadCampaignCustomerCandidatesQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ReadCandidatesAsync(r.Scope, r.Grant, r.SessionId, r.ExpectedRevision, r.Query, token));
}
