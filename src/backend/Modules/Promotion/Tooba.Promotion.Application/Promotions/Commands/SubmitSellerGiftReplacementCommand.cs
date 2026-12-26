using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Records the authenticated seller's explicit agreement to displayed replacement terms.</summary>
public sealed record SubmitSellerGiftReplacementCommand(Guid SellerPartyId, Guid RequestId,
    GiftReplacementSubmission Submission) : IRequest<Result<SellerParticipationLetter>>;

/// <summary>Invokes the owning transactional submission operation.</summary>
public sealed class SubmitSellerGiftReplacementCommandHandler(ICampaignParticipationStore store)
    : IRequestHandler<SubmitSellerGiftReplacementCommand, Result<SellerParticipationLetter>>
{
    /// <inheritdoc />
    public Task<Result<SellerParticipationLetter>> Handle(SubmitSellerGiftReplacementCommand r,
        CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.SubmitGiftReplacementAsync(r.SellerPartyId, r.RequestId,
            r.Submission, token));
}
