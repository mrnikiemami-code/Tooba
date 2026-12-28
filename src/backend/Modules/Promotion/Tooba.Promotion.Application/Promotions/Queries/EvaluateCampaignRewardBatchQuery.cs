using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Internal S13 entry point. No endpoint, checkout integration, quote or award.</summary>
public sealed record EvaluateCampaignRewardBatchQuery(Guid CartId, string? GuestSecret = null,
    CampaignSelectedPaymentMethod? SelectedPayment = null) : IRequest<Result<CampaignRewardBatchPreparation>>
{
    // The record's generated ToString would include the cart access secret.
    /// <summary>Returns only the query name; never exposes the guest access secret.</summary>
    public override string ToString() => nameof(EvaluateCampaignRewardBatchQuery);
}

/// <summary>Uses only the authenticated server identity and trusted Cart/S12 inputs.</summary>
public sealed class EvaluateCampaignRewardBatchQueryHandler(ICampaignRewardBatchReader reader,
    ICurrentAuthenticatedUser user) : IRequestHandler<EvaluateCampaignRewardBatchQuery, Result<CampaignRewardBatchPreparation>>
{
    /// <inheritdoc />
    public Task<Result<CampaignRewardBatchPreparation>> Handle(EvaluateCampaignRewardBatchQuery request,
        CancellationToken token) => PromotionOperation.ExecuteAsync(() =>
        {
            if (request.CartId == Guid.Empty || request.GuestSecret is { Length: > 256 }
                || user.IsAuthenticated && (user.UserId is null || user.UserId == Guid.Empty))
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            return reader.ReadAsync(request.CartId, user.IsAuthenticated ? user.UserId : null,
                request.GuestSecret, request.SelectedPayment, token);
        });
}
