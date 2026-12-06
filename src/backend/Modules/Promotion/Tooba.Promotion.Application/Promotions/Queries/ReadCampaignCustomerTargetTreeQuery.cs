using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Read persisted customer-target topology without bulk member identities.</summary>
public sealed record ReadCampaignCustomerTargetTreeQuery(CampaignCustomerEditScope Scope, CampaignCustomerDirectoryGrant Grant)
    : IRequest<Result<CampaignCustomerTreeReceipt>>;

public sealed class ReadCampaignCustomerTargetTreeQueryHandler(ICampaignCustomerEditStore store)
    : IRequestHandler<ReadCampaignCustomerTargetTreeQuery, Result<CampaignCustomerTreeReceipt>>
{
    public Task<Result<CampaignCustomerTreeReceipt>> Handle(ReadCampaignCustomerTargetTreeQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ReadTreeAsync(r.Scope, r.Grant, token));
}
