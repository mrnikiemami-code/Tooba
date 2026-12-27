using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>فقط فراخوان داخلی از مرز مجاز سرور، نه DTO مرورگر و نه مسیر checkout.</summary>
public sealed record RecoverCampaignEligibilitySnapshotCommand(CampaignCustomerEditScope Scope,
    CampaignCustomerDirectoryGrant Grant, Guid RevisionId, long ExpectedCampaignRevision)
    : IRequest<Result<CampaignEligibilityRecoveryResult>>;

/// <summary>هویت actor را دوباره با principal جاری تطبیق می‌دهد.</summary>
public sealed class RecoverCampaignEligibilitySnapshotCommandHandler(ICampaignEligibilityRecovery recovery,
    ICurrentAuthenticatedUser user) : IRequestHandler<RecoverCampaignEligibilitySnapshotCommand, Result<CampaignEligibilityRecoveryResult>>
{
    public Task<Result<CampaignEligibilityRecoveryResult>> Handle(RecoverCampaignEligibilitySnapshotCommand request,
        CancellationToken token) => PromotionOperation.ExecuteAsync(() =>
    {
        CampaignCustomerDirectoryGrantPolicy.Require(request.Scope, request.Grant);
        if (!user.IsAuthenticated || user.UserId != request.Scope.ActorUserId)
            throw new ContractOperationException(PromotionErrorCodes.Missing);
        if (request.RevisionId == Guid.Empty || request.ExpectedCampaignRevision < 1)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return recovery.RecoverAsync(request.Scope, request.Grant, request.RevisionId, request.ExpectedCampaignRevision, token);
    });
}
