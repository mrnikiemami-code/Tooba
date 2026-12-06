using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Bounds every browser-visible page and probe.</summary>
public static class CampaignCustomerPagePolicy
{
    public const int MaximumPageSize = 20;
    public static void Validate(GridQueryRequest query)
    {
        if (query is null || query.Page < 1 || query.Page > int.MaxValue / MaximumPageSize
            || query.PageSize is < 1 or > MaximumPageSize)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
    }

    public static Guid[] ValidateProbe(IReadOnlyCollection<Guid> ids)
    {
        if (ids is null || ids.Count is < 1 or > MaximumPageSize)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        var keys = ids.ToArray();
        if (keys.Length is < 1 or > MaximumPageSize || keys.Any(x => x == Guid.Empty)
            || keys.Distinct().Count() != keys.Length)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return keys;
    }
}
