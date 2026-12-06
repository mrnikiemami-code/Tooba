using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Accumulates only the requested visible window of a full ordered, filtered selection intersection.</summary>
internal sealed class CampaignCustomerSelectedPageWindow(int page, int pageSize)
{
    private readonly long offset = (long)(page - 1) * pageSize;
    private readonly List<Guid> ids = new(pageSize);
    internal int TotalCount { get; private set; }
    internal IReadOnlyList<Guid> Ids => ids;

    internal void Accept(IEnumerable<Guid> orderedMatches)
    {
        foreach (var id in orderedMatches) Accept(id);
    }

    internal void Accept(Guid id)
    {
        if (TotalCount >= CampaignCustomerSelectionSet.MaximumMembers)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        if (TotalCount >= offset && ids.Count < pageSize) ids.Add(id);
        TotalCount++;
    }
}
