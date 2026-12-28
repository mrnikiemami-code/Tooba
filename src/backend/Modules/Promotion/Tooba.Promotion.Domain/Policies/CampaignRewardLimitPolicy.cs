using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Pure projection of immutable authored caps. Never reads or estimates usage.</summary>
public static class CampaignRewardLimitPolicy
{
    private static readonly IReadOnlyList<string> Gates = Array.AsReadOnly(new[]
        { "GATE-BUDGET-FUNDING-RESIDUAL-REFUND", "GATE-COMPOSITION-CONFLICT" });

    /// <summary>Projects the immutable authored limits for the exact term scope.</summary>
    public static CampaignRewardLimitProposal Prepare(CampaignRewardSnapshotTerms terms, CampaignRewardScopeStamp scope)
    {
        if (!CampaignRewardDeferredBasisPolicy.MatchesTerms(scope, terms)
            || !TryRead(terms.Document.Limits, out var limits))
            return new(scope, CampaignRewardDeferredStatus.Invalid, "LIMIT_TERMS_UNPROVED", null, Gates);
        return new(scope, CampaignRewardDeferredStatus.Calculated, "AUTHORED_LIMITS_NOT_ADMITTED", limits, Gates);
    }

    /// <summary>Validates and copies authored limit metadata without reading usage.</summary>
    public static bool TryRead(LimitsInput? input, out CampaignRewardLimitMetadata? limits)
    {
        limits = null;
        if (input is null || input.MaxCampaignOrders is < 0 || input.MaxUsesPerCustomer is < 0
            || input.MaxMonetaryPerOrderMinor is long order && !CampaignRewardMath.IsMinor(order)
            || input.PerCustomerPeriod is not (null or "campaign" or "day" or "week" or "month")
            || input.MaxUsesPerCustomer.HasValue && input.PerCustomerPeriod is null
            || input.BudgetMode is not ("limited" or "unlimited")
            || input.BudgetMode == "limited" && (input.BudgetCapMinor is not long budget || !CampaignRewardMath.IsMinor(budget))
            || input.BudgetMode == "unlimited" && input.BudgetCapMinor is not null || input.FunderLimits is null)
            return false;
        var ids = new HashSet<Guid>();
        var keys = new HashSet<(string Kind, Guid? PartyId)>();
        foreach (var row in input.FunderLimits)
        {
            if (row is null || row.LimitId == Guid.Empty || !ids.Add(row.LimitId)
                || row.FunderKind is not ("platform" or "seller" or "partner")
                || row.PartyId == Guid.Empty || row.FunderKind == "platform" && row.PartyId is not null
                || row.FunderKind == "partner" && row.PartyId is null
                || row.CapMinor is long cap && !CampaignRewardMath.IsMinor(cap)
                || !keys.Add((row.FunderKind, row.PartyId))) return false;
        }
        limits = new(input.BudgetMode, input.BudgetCapMinor, input.MaxCampaignOrders, input.MaxUsesPerCustomer,
            input.PerCustomerPeriod, input.MaxMonetaryPerOrderMinor, Array.AsReadOnly(input.FunderLimits.ToArray()));
        return true;
    }

    /// <summary>Resolve a configured cap per actual provider. An explicit seller
    /// exception (even unlimited) replaces the wildcard for that seller only.</summary>
    public static bool TryResolveFunder(CampaignRewardLimitMetadata limits, string kind, Guid? partyId,
        out CampaignRewardFunderLimitMatch? match)
    {
        match = null;
        if (kind is not ("platform" or "seller" or "partner") || partyId == Guid.Empty
            || kind == "platform" && partyId is not null || kind != "platform" && partyId is null
            || limits.FunderLimits is null) return false;
        var exact = limits.FunderLimits.Where(l => l.FunderKind == kind && l.PartyId == partyId).ToArray();
        if (exact.Length > 1) return false;
        var row = exact.SingleOrDefault();
        if (row is null && kind == "seller")
        {
            var defaults = limits.FunderLimits.Where(l => l.FunderKind == "seller" && l.PartyId is null).ToArray();
            if (defaults.Length > 1) return false;
            row = defaults.SingleOrDefault();
        }
        match = new(row?.LimitId, row?.CapMinor);
        return true;
    }
}
