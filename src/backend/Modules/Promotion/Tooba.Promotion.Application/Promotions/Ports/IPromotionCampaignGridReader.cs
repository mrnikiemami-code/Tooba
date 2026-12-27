using Tooba.BuildingBlocks.Grid;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Scalar, paginated campaign grid; ownership is admitted before the query reaches this port.</summary>
public interface IPromotionCampaignGridReader
{
    Task<PromotionCampaignDraftPage> QueryAsync(Guid? authorizedOwnerSellerId, bool sellerOwnedOnly,
        GridQueryRequest query, string culture, CancellationToken token);
}
