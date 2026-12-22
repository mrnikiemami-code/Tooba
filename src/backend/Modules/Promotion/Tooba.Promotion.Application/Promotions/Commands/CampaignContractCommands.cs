using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Persists the complete S11 contract draft for one authorized campaign.</summary>
public sealed record SaveCampaignContractDraftCommand(PromotionCampaignScope Scope, long ExpectedRevision,
    string Name, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, string? Market,
    CampaignContractDocument Document) : IRequest<Result<CampaignContractSnapshot>>;

/// <summary>Handles the contract draft save through the store seam.</summary>
public sealed class SaveCampaignContractDraftCommandHandler(ICampaignContractStore store)
    : IRequestHandler<SaveCampaignContractDraftCommand, Result<CampaignContractSnapshot>>
{
    /// <inheritdoc />
    public Task<Result<CampaignContractSnapshot>> Handle(SaveCampaignContractDraftCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.SaveDraftAsync(r.Scope, r.ExpectedRevision, r.Name,
            r.EffectiveFrom, r.EffectiveTo, r.Market, r.Document, token));
}

/// <summary>Requests one frozen lifecycle transition for a campaign contract revision.</summary>
public sealed record TransitionCampaignContractCommand(PromotionCampaignScope Scope, long ExpectedRevision,
    Guid RevisionId, string NextStatus, string? Reason, Guid? ActorPartyId)
    : IRequest<Result<CampaignContractTransitionResult>>;

/// <summary>Handles lifecycle transitions, enforcing frozen gates inside the store seam.</summary>
public sealed class TransitionCampaignContractCommandHandler(ICampaignContractStore store)
    : IRequestHandler<TransitionCampaignContractCommand, Result<CampaignContractTransitionResult>>
{
    /// <inheritdoc />
    public Task<Result<CampaignContractTransitionResult>> Handle(TransitionCampaignContractCommand r,
        CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.TransitionAsync(r.Scope, r.ExpectedRevision, r.RevisionId,
            r.NextStatus, r.Reason, r.ActorPartyId, token));
}

/// <summary>Approves one pending gift valuation through the server-authorized store seam.</summary>
public sealed record ApproveCampaignGiftValuationCommand(PromotionCampaignScope Scope,
    GiftValuationApprovalActor Actor, GiftValuationApprovalRequest Request)
    : IRequest<Result<CampaignContractSnapshot>>;

/// <summary>Handles gift valuation approval, keeping authority resolution inside the store seam.</summary>
public sealed class ApproveCampaignGiftValuationCommandHandler(ICampaignContractStore store)
    : IRequestHandler<ApproveCampaignGiftValuationCommand, Result<CampaignContractSnapshot>>
{
    /// <inheritdoc />
    public Task<Result<CampaignContractSnapshot>> Handle(ApproveCampaignGiftValuationCommand r,
        CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ApproveGiftValuationAsync(r.Scope, r.Actor, r.Request, token));
}
