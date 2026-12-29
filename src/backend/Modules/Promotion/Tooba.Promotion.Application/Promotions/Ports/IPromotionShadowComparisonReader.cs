using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Read-only diagnostic calculation; authoritative owner sources are mandatory.</summary>
public interface IPromotionShadowComparisonReader
{
    Task<Result<PromotionShadowAssessment>> CompareAsync(ComparePromotionShadowRequest request, CancellationToken token);
}
