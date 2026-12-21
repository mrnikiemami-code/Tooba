using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Allocates new physical child row identities for an immutable contract successor.
/// Offer/Party/Bundle references remain unchanged; all internal foreign references move together.</summary>
public static class CampaignContractRevisionIdentity
{
    /// <summary>Clones a validated document into a new revision without reusing historical primary keys.</summary>
    public static CampaignContractDocument Clone(CampaignContractDocument document, Func<Guid> nextId)
    {
        ArgumentNullException.ThrowIfNull(nextId);
        var map = new Dictionary<Guid, Guid>();
        var generated = new HashSet<Guid>();
        void Allocate(Guid old)
        {
            if (old == Guid.Empty || map.ContainsKey(old)) CampaignContractRules.Invalid();
            var id = nextId();
            if (id == Guid.Empty || id == old || !generated.Add(id)) CampaignContractRules.Invalid();
            map.Add(old, id);
        }
        foreach (var benefit in document.Benefits)
        {
            Allocate(benefit.BenefitId);
            foreach (var row in benefit.GiftItems) Allocate(row.RowId);
            foreach (var target in benefit.SetPriceTargets) Allocate(target.TargetId);
            foreach (var row in benefit.CombinationItems) Allocate(row.CombinationItemId);
            foreach (var tier in benefit.Tiers)
            {
                Allocate(tier.TierId);
                foreach (var row in tier.Components) Allocate(row.ComponentId);
                foreach (var row in tier.Gifts) Allocate(row.RowId);
                foreach (var cap in tier.Caps) Allocate(cap.CapId);
            }
            foreach (var valuation in benefit.GiftValuations) Allocate(valuation.ValuationId);
        }
        foreach (var plan in document.FundingPlans)
        {
            Allocate(plan.PlanId);
            foreach (var allocation in plan.Allocations) Allocate(allocation.AllocationId);
        }
        if (document.Limits is { } limits)
            foreach (var limit in limits.FunderLimits) Allocate(limit.LimitId);

        Guid Id(Guid old)
        {
            if (!map.TryGetValue(old, out var id)) CampaignContractRules.Invalid();
            return id;
        }
        Guid? Optional(Guid? value) => value is { } old ? Id(old) : null;
        GiftRowInput Gift(GiftRowInput row) => row with { RowId = Id(row.RowId) };
        TierInput Tier(TierInput row) => row with
        {
            TierId = Id(row.TierId),
            Components = row.Components.Select(c => c with { ComponentId = Id(c.ComponentId) }).ToArray(),
            Gifts = row.Gifts.Select(Gift).ToArray(),
            Caps = row.Caps.Select(c => c with
            {
                CapId = Id(c.CapId), ComponentId = Optional(c.ComponentId), TierGiftId = Optional(c.TierGiftId),
            }).ToArray(),
        };
        return document with
        {
            Benefits = document.Benefits.Select(b => b with
            {
                BenefitId = Id(b.BenefitId),
                GiftItems = b.GiftItems.Select(Gift).ToArray(),
                SetPriceTargets = b.SetPriceTargets.Select(t => t with { TargetId = Id(t.TargetId) }).ToArray(),
                CombinationItems = b.CombinationItems.Select(c => c with { CombinationItemId = Id(c.CombinationItemId) }).ToArray(),
                Tiers = b.Tiers.Select(Tier).ToArray(),
                Caps = b.Caps.Select(c => c with { BenefitId = Id(c.BenefitId) }).ToArray(),
                GiftValuations = b.GiftValuations.Select(v => v with
                {
                    ValuationId = Id(v.ValuationId), BenefitId = Id(v.BenefitId),
                    GiftItemId = Optional(v.GiftItemId), TierGiftId = Optional(v.TierGiftId),
                }).ToArray(),
            }).ToArray(),
            FundingPlans = document.FundingPlans.Select(p => p with
            {
                PlanId = Id(p.PlanId), BenefitId = Optional(p.BenefitId),
                Allocations = p.Allocations.Select(a => a with { AllocationId = Id(a.AllocationId) }).ToArray(),
            }).ToArray(),
            Limits = document.Limits is { } current
                ? current with { FunderLimits = current.FunderLimits.Select(f => f with { LimitId = Id(f.LimitId) }).ToArray() }
                : null,
        };
    }
}
