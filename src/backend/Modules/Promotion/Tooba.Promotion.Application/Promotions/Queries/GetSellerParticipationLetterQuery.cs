using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Authorized read-only participation query.</summary>
public sealed record GetSellerParticipationLetterQuery(Guid SellerPartyId, Guid RequestId) : IRequest<Result<SellerParticipationLetter>>;

/// <summary>Executes the owning read without mutating campaign state.</summary>
public sealed class GetSellerParticipationLetterQueryHandler(ICampaignParticipationStore store)
    : IRequestHandler<GetSellerParticipationLetterQuery, Result<SellerParticipationLetter>>
{
    /// <inheritdoc />
    public Task<Result<SellerParticipationLetter>> Handle(GetSellerParticipationLetterQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.GetLetterAsync(r.SellerPartyId, r.RequestId, token));
}
