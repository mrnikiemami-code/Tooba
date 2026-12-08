using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Streams bounded distinct UUID batches. The caller owns one rollback-capable transaction for all writes.</summary>
internal static class CampaignCustomerMatchingBatch
{
    internal const int BatchSize = OrderedSelectionBatches.BatchSize;

    internal static async Task<int> StageAsync(IAsyncEnumerable<Guid> matches, int expectedCount, int initialCount,
        Func<Guid[], CancellationToken, Task<int>> stage, CancellationToken token)
    {
        if (matches is null || expectedCount < 0 || expectedCount > CampaignCustomerSelectionSet.MaximumMembers
            || initialCount < 0 || initialCount > CampaignCustomerSelectionSet.MaximumMembers)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        var added = 0;
        await OrderedSelectionBatches.ProcessAsync(matches, expectedCount, async (ids, ct) =>
        {
            var actual = await stage(ids, ct);
            if (actual < 0 || actual > ids.Length)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            added += actual;
            if ((long)initialCount + added > CampaignCustomerSelectionSet.MaximumMembers)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        }, () => new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict), token);
        return added;
    }
}
