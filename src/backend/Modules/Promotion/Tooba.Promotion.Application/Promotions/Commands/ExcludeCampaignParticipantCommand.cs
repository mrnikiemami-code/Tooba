using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Excludes one seller recipient from the currently confirmed campaign revision.</summary>
public sealed record ExcludeCampaignParticipantCommand(PromotionCampaignScope Scope, long CampaignRevision,
    Guid SellerPartyId) : IRequest<Result<SellerParticipationExclusionReceipt>>;

/// <summary>Invokes the owning transactional exclusion operation.</summary>
public sealed class ExcludeCampaignParticipantCommandHandler(ICampaignParticipationStore store)
    : IRequestHandler<ExcludeCampaignParticipantCommand, Result<SellerParticipationExclusionReceipt>>
{
    public Task<Result<SellerParticipationExclusionReceipt>> Handle(ExcludeCampaignParticipantCommand r,
        CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            if (r.Scope.CampaignId == Guid.Empty || r.CampaignRevision < 1 || r.SellerPartyId == Guid.Empty)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            return await store.ExcludeAsync(r.Scope, r.CampaignRevision, r.SellerPartyId, token);
        });
}
