using System.Collections.Concurrent;
using Tooba.BuildingBlocks;

namespace Tooba.Promotion.Infrastructure.Directories;

// Only the in-progress immutable value is shared, never a DbContext, factory or request scope.
internal class CampaignSnapshotLoadCoordinator<T> where T : class
{
    private readonly ConcurrentDictionary<CacheKey, TaskCompletionSource<T?>> _slots = new();

    internal (TaskCompletionSource<T?> Slot, bool Owner) Claim(CacheKey key)
    {
        var own = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = _slots.GetOrAdd(key, own);
        return (current, ReferenceEquals(current, own));
    }

    internal void Release(CacheKey key, TaskCompletionSource<T?> slot) =>
        _slots.TryRemove(new KeyValuePair<CacheKey, TaskCompletionSource<T?>>(key, slot));

    internal int Count => _slots.Count;
}

internal sealed class CampaignEligibilityLoadCoordinator : CampaignSnapshotLoadCoordinator<EligibilityRulePayload> { }
internal sealed class CampaignRewardLoadCoordinator : CampaignSnapshotLoadCoordinator<RewardCachePayload> { }
