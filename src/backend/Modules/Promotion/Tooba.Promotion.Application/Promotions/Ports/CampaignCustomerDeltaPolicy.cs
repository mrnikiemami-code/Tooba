using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Validates the entire explicit operation before any directory read or write.</summary>
public static class CampaignCustomerDeltaPolicy
{
    public const int MaximumIds = 200;

    public static (Guid[] Add, Guid[] Remove) Validate(IReadOnlyCollection<Guid> add, IReadOnlyCollection<Guid> remove)
    {
        if (add is null || remove is null || (long)add.Count + remove.Count is < 1 or > MaximumIds)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        var a = add.ToArray();
        var r = remove.ToArray();
        if ((long)a.Length + r.Length is < 1 or > MaximumIds || a.Concat(r).Any(x => x == Guid.Empty)
            || a.Concat(r).Distinct().Count() != a.Length + r.Length)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return (a, r);
    }
}
