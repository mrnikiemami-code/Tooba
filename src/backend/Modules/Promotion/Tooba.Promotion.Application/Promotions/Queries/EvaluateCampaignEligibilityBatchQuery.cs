using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>خواندن داخلی پیش‌نمایش صلاحیت سبد؛ هیچ endpoint یا مسیر تسویه به آن متصل نیست.</summary>
public sealed record EvaluateCampaignEligibilityBatchQuery(Guid CartId, string? GuestSecret = null)
    : IRequest<Result<CampaignCartEligibilityPreview>>;

/// <summary>هویت درخواست را از principal سرور می‌گیرد، نه داده ارسالی کاربر.</summary>
public sealed class EvaluateCampaignEligibilityBatchQueryHandler(ICampaignCartEligibilityReader reader,
    ICurrentAuthenticatedUser user)
    : IRequestHandler<EvaluateCampaignEligibilityBatchQuery, Result<CampaignCartEligibilityPreview>>
{
    /// <inheritdoc />
    public Task<Result<CampaignCartEligibilityPreview>> Handle(EvaluateCampaignEligibilityBatchQuery request,
        CancellationToken token) => PromotionOperation.ExecuteAsync(() =>
        {
            if (request.CartId == Guid.Empty || request.GuestSecret is { Length: > 256 }
                || user.IsAuthenticated && (user.UserId is null || user.UserId == Guid.Empty))
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            return reader.ReadAsync(request.CartId, user.IsAuthenticated ? user.UserId : null,
                request.GuestSecret, token);
        });
}
