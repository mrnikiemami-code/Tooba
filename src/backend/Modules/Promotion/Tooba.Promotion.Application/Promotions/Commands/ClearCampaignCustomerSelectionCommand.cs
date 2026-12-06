using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Internal clear of the effective selection, not deletion of committed campaign membership.</summary>
public sealed record ClearCampaignCustomerSelectionCommand(CampaignCustomerEditScope Scope, CampaignCustomerDirectoryGrant Grant,
    Guid SessionId, Guid OperationId, long ExpectedRevision) : IRequest<Result<CampaignCustomerDeltaReceipt>>;

public sealed class ClearCampaignCustomerSelectionCommandHandler(ICampaignCustomerEditStore store)
    : IRequestHandler<ClearCampaignCustomerSelectionCommand, Result<CampaignCustomerDeltaReceipt>>
{
    public Task<Result<CampaignCustomerDeltaReceipt>> Handle(ClearCampaignCustomerSelectionCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ClearAsync(r.Scope, r.Grant, r.SessionId, r.OperationId, r.ExpectedRevision, token));
}
