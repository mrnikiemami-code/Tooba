using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Authorized read-only participation query.</summary>
public sealed record GetCampaignParticipationSummaryQuery(PromotionCampaignScope Scope) : IRequest<Result<CampaignParticipationSummary>>;

/// <summary>Executes the owning read without mutating campaign state.</summary>
public sealed class GetCampaignParticipationSummaryQueryHandler(ICampaignParticipationStore store)
    : IRequestHandler<GetCampaignParticipationSummaryQuery, Result<CampaignParticipationSummary>>
{
    /// <inheritdoc />
    public Task<Result<CampaignParticipationSummary>> Handle(GetCampaignParticipationSummaryQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.GetSummaryAsync(r.Scope, token));
}
