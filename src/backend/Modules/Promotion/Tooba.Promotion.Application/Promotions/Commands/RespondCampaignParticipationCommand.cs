using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Records the authorized recipient's response to a single request.</summary>
public sealed record RespondCampaignParticipationCommand(Guid SellerPartyId, Guid RequestId, bool Accept)
    : IRequest<Result<SellerParticipationLetter>>;

/// <summary>Invokes the owning transactional response operation.</summary>
public sealed class RespondCampaignParticipationCommandHandler(ICampaignParticipationStore store)
    : IRequestHandler<RespondCampaignParticipationCommand, Result<SellerParticipationLetter>>
{
    /// <inheritdoc />
    public Task<Result<SellerParticipationLetter>> Handle(RespondCampaignParticipationCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.RespondAsync(r.SellerPartyId, r.RequestId, r.Accept, token));
}
