using MediatR;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Internal command only: public API and independently authorized directory-grant resolution belong to S06.</summary>
public sealed record SelectAllCampaignCustomersCommand(CampaignCustomerEditScope Scope,
    CampaignCustomerAdminDirectoryGrant DirectoryGrant, Guid SessionId, long ExpectedRevision,
    int ExpectedMatchingCount, GridQueryRequest Query) : IRequest<Result<CampaignCustomerAllMatchingReceipt>>;

public sealed class SelectAllCampaignCustomersCommandHandler(ICampaignCustomerEditStore store,
    ICampaignCustomerMatchingSource source)
    : IRequestHandler<SelectAllCampaignCustomersCommand, Result<CampaignCustomerAllMatchingReceipt>>
{
    public Task<Result<CampaignCustomerAllMatchingReceipt>> Handle(SelectAllCampaignCustomersCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.SelectAllMatchingAsync(r.Scope, r.DirectoryGrant, r.SessionId,
            r.ExpectedRevision, r.ExpectedMatchingCount, source.ReadAdminMatches(r.Scope, r.DirectoryGrant, r.Query, token), token));
}
