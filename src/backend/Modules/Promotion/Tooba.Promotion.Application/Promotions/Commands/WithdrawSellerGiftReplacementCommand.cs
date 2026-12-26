using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Withdraws the authenticated seller's still-pending replacement proposal.</summary>
public sealed record WithdrawSellerGiftReplacementCommand(Guid SellerPartyId, Guid RequestId, Guid ProposalId,
    int ProposalVersion) : IRequest<Result<SellerParticipationLetter>>;

/// <summary>Invokes the owning transactional withdrawal operation.</summary>
public sealed class WithdrawSellerGiftReplacementCommandHandler(ICampaignParticipationStore store)
    : IRequestHandler<WithdrawSellerGiftReplacementCommand, Result<SellerParticipationLetter>>
{
    /// <inheritdoc />
    public Task<Result<SellerParticipationLetter>> Handle(WithdrawSellerGiftReplacementCommand r,
        CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.WithdrawGiftReplacementAsync(r.SellerPartyId, r.RequestId,
            r.ProposalId, r.ProposalVersion, token));
}
