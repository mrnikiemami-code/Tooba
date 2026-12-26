using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Approves one exact pending seller gift-replacement proposal and finalizes participation.</summary>
public sealed record ApproveCampaignGiftReplacementCommand(CampaignCustomerEditScope Scope, Guid RequestId,
    Guid ProposalId, int ProposalVersion, string TermsFingerprint)
    : IRequest<Result<CampaignGiftReplacementDecisionReceipt>>;

/// <summary>Invokes the owning atomic approval operation.</summary>
public sealed class ApproveCampaignGiftReplacementCommandHandler(ICampaignParticipationStore store)
    : IRequestHandler<ApproveCampaignGiftReplacementCommand, Result<CampaignGiftReplacementDecisionReceipt>>
{
    /// <inheritdoc />
    public Task<Result<CampaignGiftReplacementDecisionReceipt>> Handle(ApproveCampaignGiftReplacementCommand r,
        CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ApproveGiftReplacementAsync(r.Scope, r.RequestId,
            r.ProposalId, r.ProposalVersion, r.TermsFingerprint, token));
}

/// <summary>Rejects one exact pending seller gift-replacement proposal; the letter stays unanswered.</summary>
public sealed record RejectCampaignGiftReplacementCommand(CampaignCustomerEditScope Scope, Guid RequestId,
    Guid ProposalId, int ProposalVersion, string TermsFingerprint)
    : IRequest<Result<CampaignGiftReplacementDecisionReceipt>>;

/// <summary>Invokes the owning rejection operation.</summary>
public sealed class RejectCampaignGiftReplacementCommandHandler(ICampaignParticipationStore store)
    : IRequestHandler<RejectCampaignGiftReplacementCommand, Result<CampaignGiftReplacementDecisionReceipt>>
{
    /// <inheritdoc />
    public Task<Result<CampaignGiftReplacementDecisionReceipt>> Handle(RejectCampaignGiftReplacementCommand r,
        CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.RejectGiftReplacementAsync(r.Scope, r.RequestId,
            r.ProposalId, r.ProposalVersion, r.TermsFingerprint, token));
}
