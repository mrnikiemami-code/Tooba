using Tooba.Party.Contracts.Ports;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed record RewardPartnerRead(IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> RequiredByRevision,
    IReadOnlySet<Guid> Eligible);

// Registry eligibility is not campaign acceptance or settlement authorization; only IDs are retained.
internal sealed class CampaignRewardPartnerReader(ICommercialPartnerRegistry registry)
{
    internal async Task<RewardPartnerRead> ReadAsync(IReadOnlyDictionary<Guid, RewardSnapshotRead> snapshots,
        CampaignRewardWorkBudget budget, CancellationToken token, Guid? targetBenefit = null)
    {
        var required = snapshots.Values.ToDictionary(s => s.Terms.RevisionId,
            s => (IReadOnlySet<Guid>)Required(s.Terms, targetBenefit));
        var keys = required.Values.SelectMany(ids => ids).Distinct().ToArray();
        budget.ChargeWork(2L * keys.Length); // lookup and final fence
        return new(required, await ResolveAsync(keys, token));
    }

    private static HashSet<Guid> Required(Tooba.Promotion.Domain.ValueObjects.CampaignRewardSnapshotTerms terms, Guid? target)
    {
        var plans = terms.Document.FundingPlans;
        if (target is Guid benefit)
        {
            var overrides = plans.Where(p => p.PlanScope == "benefit_override" && p.BenefitId == benefit).ToArray();
            var defaults = plans.Where(p => p.PlanScope == "campaign_default" && p.BenefitId == null).ToArray();
            if (defaults.Length != 1 || overrides.Length > 1) return [];
            plans = [overrides.SingleOrDefault() ?? defaults[0]];
        }
        return plans.SelectMany(p => p.Allocations).Where(a => a.PartyType == "partner" && a.PartyId.HasValue)
            .Select(a => a.PartyId!.Value)
            .Concat(target.HasValue ? Enumerable.Empty<Guid>() : terms.Document.Limits?.FunderLimits
                .Where(f => f.FunderKind == "partner" && f.PartyId.HasValue).Select(f => f.PartyId!.Value) ?? []).ToHashSet();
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
