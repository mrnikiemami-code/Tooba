using Tooba.Party.Contracts.Ports;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed record RewardPartnerRead(IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> RequiredByRevision,
    IReadOnlySet<Guid> Eligible);

// Registry eligibility is not campaign acceptance or settlement authorization; only IDs are retained.
internal sealed class CampaignRewardPartnerReader(ICommercialPartnerRegistry registry)
{
    internal async Task<RewardPartnerRead> ReadAsync(IReadOnlyDictionary<Guid, RewardSnapshotRead> snapshots,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        var required = snapshots.Values.ToDictionary(s => s.Terms.RevisionId,
            s => (IReadOnlySet<Guid>)s.Terms.Document.FundingPlans.SelectMany(p => p.Allocations)
                .Where(a => a.PartyType == "partner" && a.PartyId.HasValue).Select(a => a.PartyId!.Value)
                .Concat(s.Terms.Document.Limits?.FunderLimits.Where(f => f.FunderKind == "partner" && f.PartyId.HasValue)
                    .Select(f => f.PartyId!.Value) ?? []).ToHashSet());
        var keys = required.Values.SelectMany(ids => ids).Distinct().ToArray();
        budget.ChargeWork(2L * keys.Length); // lookup and final fence
        return new(required, await ResolveAsync(keys, token));
    }

    internal async Task<IReadOnlySet<Guid>> VerifyAsync(RewardPartnerRead before, CancellationToken token)
    {
        var refreshed = await ResolveAsync(before.RequiredByRevision.Values.SelectMany(ids => ids).Distinct().ToArray(), token);
        var changed = before.Eligible.Except(refreshed).Concat(refreshed.Except(before.Eligible)).ToHashSet();
        return before.RequiredByRevision.Where(p => p.Value.Overlaps(changed)).Select(p => p.Key).ToHashSet();
    }

    private async Task<IReadOnlySet<Guid>> ResolveAsync(IReadOnlyCollection<Guid> ids, CancellationToken token)
    {
        var found = await CampaignRewardSupplyReader.ReadBatchAsync(ids, registry.ResolveEligibleAsync, token);
        return found.Where(p => p.Key == p.Value.PartyId && p.Value.IsEligible).Select(p => p.Key).ToHashSet();
    }
}
