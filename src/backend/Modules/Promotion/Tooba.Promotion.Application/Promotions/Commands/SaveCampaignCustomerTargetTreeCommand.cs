using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Author a bounded campaign customer tree independently of bulk member selection.</summary>
public sealed record SaveCampaignCustomerTargetTreeCommand(CampaignCustomerEditScope Scope, CampaignCustomerDirectoryGrant Grant,
    long ExpectedCampaignRevision, CampaignCustomerTreeDefinition Definition) : IRequest<Result<CampaignCustomerTreeReceipt>>;

public sealed class SaveCampaignCustomerTargetTreeCommandHandler(ICampaignCustomerEditStore store)
    : IRequestHandler<SaveCampaignCustomerTargetTreeCommand, Result<CampaignCustomerTreeReceipt>>
{
    public Task<Result<CampaignCustomerTreeReceipt>> Handle(SaveCampaignCustomerTargetTreeCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.SaveTreeAsync(r.Scope, r.Grant, r.ExpectedCampaignRevision, r.Definition, token));
}
