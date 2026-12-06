using System.Runtime.CompilerServices;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Adaptive bounded intersection of the two module-owned snapshots; no cross-module SQL.</summary>
internal static class CampaignCustomerSelectionIntersection
{
    // Strategy hints only, to be tuned against real query plans and measured latency.
    internal const int MergeThreshold = 2000;
    internal static bool UseMerge(int selectedCount, int matchingHint) =>
        selectedCount >= MergeThreshold && matchingHint >= 0 && matchingHint <= 4L * selectedCount;

    internal static async IAsyncEnumerable<Guid> MergeAsync(IAsyncEnumerable<Guid> selected,
        IAsyncEnumerable<Guid> matching, [EnumeratorCancellation] CancellationToken token)
    {
        await using var left = selected.GetAsyncEnumerator(token);
        await using var right = matching.GetAsyncEnumerator(token);
        var hasRight = await right.MoveNextAsync();
        Guid? previousLeft = null;
        Guid? previousRight = null;
        while (await left.MoveNextAsync())
        {
            token.ThrowIfCancellationRequested();
            var id = left.Current;
            RequireAscending(previousLeft, id);
            previousLeft = id;
            while (hasRight && right.Current.CompareTo(id) < 0)
            {
                RequireAscending(previousRight, right.Current);
                previousRight = right.Current;
                hasRight = await right.MoveNextAsync();
            }
            if (hasRight && right.Current == id)
            {
                RequireAscending(previousRight, right.Current);
                previousRight = right.Current;
                yield return id;
                hasRight = await right.MoveNextAsync();
            }
        }
        // Both enumerators are disposed before the caller hydrates a page. An unconsumed read-only
        // source transaction is harmless; the effective selection stream always reaches its count check.
    }

    private static void RequireAscending(Guid? prior, Guid id)
    {
        if (id == Guid.Empty || (prior.HasValue && prior.Value.CompareTo(id) >= 0))
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
    }
}
