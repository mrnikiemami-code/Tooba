using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Internal bounded explicit selection change; actor and directory grant come from trusted server authorization.</summary>
public sealed record ApplyCampaignCustomerDeltaCommand(CampaignCustomerEditScope Scope, CampaignCustomerDirectoryGrant Grant,
    Guid SessionId, Guid OperationId, long ExpectedRevision, IReadOnlyCollection<Guid> Add, IReadOnlyCollection<Guid> Remove)
    : IRequest<Result<CampaignCustomerDeltaReceipt>>;

public sealed class ApplyCampaignCustomerDeltaCommandHandler(ICampaignCustomerEditStore store)
    : IRequestHandler<ApplyCampaignCustomerDeltaCommand, Result<CampaignCustomerDeltaReceipt>>
{
    public Task<Result<CampaignCustomerDeltaReceipt>> Handle(ApplyCampaignCustomerDeltaCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ApplyDeltaAsync(r.Scope, r.Grant, r.SessionId, r.OperationId, r.ExpectedRevision, r.Add, r.Remove, token));
}
