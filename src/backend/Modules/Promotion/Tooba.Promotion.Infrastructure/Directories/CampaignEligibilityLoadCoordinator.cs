using System.Collections.Concurrent;
using Tooba.BuildingBlocks;

namespace Tooba.Promotion.Infrastructure.Directories;

// Only the in-progress immutable value is shared, never a DbContext, factory or request scope.
internal sealed class CampaignEligibilityLoadCoordinator
{
    private readonly ConcurrentDictionary<CacheKey, TaskCompletionSource<EligibilityRulePayload?>> _slots = new();

    internal (TaskCompletionSource<EligibilityRulePayload?> Slot, bool Owner) Claim(CacheKey key)
    {
        var own = new TaskCompletionSource<EligibilityRulePayload?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = _slots.GetOrAdd(key, own);
        return (current, ReferenceEquals(current, own));
    }

    internal void Release(CacheKey key, TaskCompletionSource<EligibilityRulePayload?> slot) =>
        _slots.TryRemove(new KeyValuePair<CacheKey, TaskCompletionSource<EligibilityRulePayload?>>(key, slot));

    internal int Count => _slots.Count;
}
