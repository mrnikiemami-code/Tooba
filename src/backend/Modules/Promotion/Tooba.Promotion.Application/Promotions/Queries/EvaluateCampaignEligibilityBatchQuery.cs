using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>خواندن داخلی پیش‌نمایش صلاحیت سبد؛ هیچ endpoint یا مسیر تسویه به آن متصل نیست.</summary>
public sealed record EvaluateCampaignEligibilityBatchQuery(Guid CartId, string? GuestSecret = null,
    CampaignSelectedPaymentMethod? SelectedPayment = null)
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
                request.GuestSecret, token, request.SelectedPayment);
        });
}

/// <summary>خواندن دسته‌ای کارت‌ها؛ فقط شناسه مرجع، نه قیمت، فروشنده، مقدار یا کاربر.</summary>
public sealed record EvaluateCampaignCardEligibilityBatchQuery(IReadOnlyList<Guid> OfferIds)
    : IRequest<Result<CampaignCardEligibilityPreview>>;

/// <summary>ارزیابی کارت‌ها در همان scope و principal، بدون سبد و بدون اجرای اقتصادی.</summary>
public sealed class EvaluateCampaignCardEligibilityBatchQueryHandler(ICampaignCartEligibilityReader reader,
    ICurrentAuthenticatedUser user)
    : IRequestHandler<EvaluateCampaignCardEligibilityBatchQuery, Result<CampaignCardEligibilityPreview>>
{
    /// <inheritdoc />
    public Task<Result<CampaignCardEligibilityPreview>> Handle(EvaluateCampaignCardEligibilityBatchQuery request,
        CancellationToken token) => PromotionOperation.ExecuteAsync(() =>
        {
            if (request.OfferIds is null || request.OfferIds.Count is < 1 or > 40
                || request.OfferIds.Contains(Guid.Empty) || request.OfferIds.Distinct().Count() != request.OfferIds.Count
                || user.IsAuthenticated && (user.UserId is null || user.UserId == Guid.Empty))
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            return reader.ReadCardsAsync(request.OfferIds, user.IsAuthenticated ? user.UserId : null, token);
        });
}
