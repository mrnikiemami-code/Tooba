using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Independent read of the latest S11 contract revision for one campaign.</summary>
public sealed record GetCampaignContractQuery(PromotionCampaignScope Scope, Guid? RevisionId = null)
    : IRequest<Result<CampaignContractSnapshot>>;

/// <summary>Handles the contract snapshot read through the store seam.</summary>
public sealed class GetCampaignContractQueryHandler(ICampaignContractStore store)
    : IRequestHandler<GetCampaignContractQuery, Result<CampaignContractSnapshot>>
{
    /// <inheritdoc />
    public Task<Result<CampaignContractSnapshot>> Handle(GetCampaignContractQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.GetAsync(r.Scope, token, r.RevisionId));
}
