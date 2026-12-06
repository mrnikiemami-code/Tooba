using MediatR;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Internal read of the count and fingerprint to be confirmed; public authorization is S06.</summary>
public sealed record PreviewCampaignCustomerMatchesQuery(CampaignCustomerEditScope Scope,
    CampaignCustomerAdminDirectoryGrant DirectoryGrant, GridQueryRequest Query)
    : IRequest<Result<CampaignCustomerMatchingPreview>>;

public sealed class PreviewCampaignCustomerMatchesQueryHandler(ICampaignCustomerMatchingSource source)
    : IRequestHandler<PreviewCampaignCustomerMatchesQuery, Result<CampaignCustomerMatchingPreview>>
{
    public Task<Result<CampaignCustomerMatchingPreview>> Handle(PreviewCampaignCustomerMatchesQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => source.PreviewAdminMatchesAsync(r.Scope, r.DirectoryGrant, r.Query, token));
}
