using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Infrastructure.Adapters;

internal sealed class PromotionShadowComparisonV2Adapter(ISender sender) : IPromotionShadowComparisonV2
{
    public Task<Result<PromotionShadowAssessment>> CompareAsync(ComparePromotionShadowRequest request, CancellationToken token) =>
        sender.Send(new ComparePromotionShadowQuery(request), token);
}
