using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Streams bounded distinct UUID batches. The caller owns one rollback-capable transaction for all writes.</summary>
internal static class CampaignCustomerMatchingBatch
{
    internal const int BatchSize = 200;

    internal static async Task<int> StageAsync(IAsyncEnumerable<Guid> matches, int expectedCount, int initialCount,
        Func<Guid[], CancellationToken, Task<int>> stage, CancellationToken token)
    {
        if (matches is null || expectedCount < 0 || expectedCount > CampaignCustomerSelectionSet.MaximumMembers
            || initialCount < 0 || initialCount > CampaignCustomerSelectionSet.MaximumMembers)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        var batch = new List<Guid>(BatchSize);
        Guid? previous = null;
        var seen = 0;
        var added = 0;

        async Task FlushAsync()
        {
            if (batch.Count == 0) return;
            token.ThrowIfCancellationRequested();
            var actual = await stage(batch.ToArray(), token);
            if (actual < 0 || actual > batch.Count)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            added += actual;
            if ((long)initialCount + added > CampaignCustomerSelectionSet.MaximumMembers)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            batch.Clear();
        }

        await foreach (var id in matches.WithCancellation(token))
        {
            token.ThrowIfCancellationRequested();
            // Order contract supplies unique ascending UUIDs. Reject a broken stream rather than silently miscounting.
            if (id == Guid.Empty || (previous.HasValue && id.CompareTo(previous.Value) <= 0) || seen == expectedCount)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            previous = id;
            seen++;
            batch.Add(id);
            if (batch.Count == BatchSize) await FlushAsync();
        }
        if (seen != expectedCount)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        await FlushAsync();
        token.ThrowIfCancellationRequested();
        return added;
    }
}
