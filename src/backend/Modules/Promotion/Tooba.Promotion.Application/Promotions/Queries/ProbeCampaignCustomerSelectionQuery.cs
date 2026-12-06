using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Only resolves selected state of a visible authorized page.</summary>
public sealed record ProbeCampaignCustomerSelectionQuery(CampaignCustomerEditScope Scope, CampaignCustomerDirectoryGrant Grant,
    Guid SessionId, long ExpectedRevision, IReadOnlyCollection<Guid> Ids) : IRequest<Result<CampaignCustomerProbeReceipt>>;

public sealed class ProbeCampaignCustomerSelectionQueryHandler(ICampaignCustomerEditStore store)
    : IRequestHandler<ProbeCampaignCustomerSelectionQuery, Result<CampaignCustomerProbeReceipt>>
{
    public Task<Result<CampaignCustomerProbeReceipt>> Handle(ProbeCampaignCustomerSelectionQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ProbeAsync(r.Scope, r.Grant, r.SessionId, r.ExpectedRevision, r.Ids, token));
}
