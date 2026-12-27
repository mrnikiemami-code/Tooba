using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Project independent reward results into an exact cost vector per benefit.
/// Never combine candidate benefits, manufacture missing cost, or infer an award.</summary>
public static class CampaignRewardCostPolicy
{
    private sealed record Paid(Guid SellerId, Guid PriceId, long BaseMinor);
    private sealed record Dimension(long? Amount, CampaignRewardDeferredStatus Status, IReadOnlyList<CampaignRewardCostPortion> Portions)
    {
        internal static Dimension Unknown(CampaignRewardDeferredStatus status = CampaignRewardDeferredStatus.Blocked) => new(null, status, []);
        internal static Dimension Known(long amount, IReadOnlyList<CampaignRewardCostPortion>? portions = null) =>
            new(amount, amount == 0 ? CampaignRewardDeferredStatus.NoAward : CampaignRewardDeferredStatus.Calculated, portions ?? []);
    }

    public static IReadOnlyList<CampaignRewardCostProposal> ProjectIndependent(CampaignRewardSnapshotTerms terms,
        CampaignRewardScopeStamp stamp, CampaignRewardCandidateFacts facts, bool marketplace,
        CampaignRewardLimitProposal limits, CampaignRewardCostSources sources)
    {
        var paid = new Dictionary<Guid, Paid>();
        bool scopeProved = facts.CurrencyScale == stamp.CurrencyScale
            && CampaignRewardDeferredBasisPolicy.TryPaidScope(terms, stamp, facts.PaidMoneyBasis, out var scope)
            && scope is not null;
        if (scopeProved)
            foreach (var group in facts.PaidMoneyBasis!.Groups)
                foreach (var line in group.Lines)
                    paid.Add(line.LineId, new(group.Key.SellerId, group.Key.Price.PriceId, line.BaseMinor));
        CampaignRewardLimitMetadata? metadata = null;
        if (limits.Status == CampaignRewardDeferredStatus.Calculated && limits.Limits is not null
            && CampaignRewardDeferredBasisPolicy.MatchesScope(limits.Scope, stamp))
            CampaignRewardLimitPolicy.TryRead(terms.Document.Limits, out metadata);
        var plans = CampaignRewardFundingPlanIndex.Create(terms);
        var goods = sources.Goods.ToLookup(p => p.BenefitId);
        var tiers = sources.Tiers.ToLookup(p => p.BenefitId);
        var set = sources.SetPrices.ToLookup(p => p.BenefitId);
        var bundles = sources.EconomicBundles.ToLookup(p => p.BenefitId);
        var gifts = sources.Gifts.ToLookup(p => p.BenefitId);
        var choices = sources.Choices.ToLookup(p => p.BenefitId);
        var shipping = sources.Shipping.ToLookup(p => p.BenefitId);
        var credit = sources.Credit.ToLookup(p => p.BenefitId);
        var loyalty = sources.Loyalty.ToLookup(p => p.BenefitId);
        bool ExactCurrency(string currency, int scale) => currency == stamp.Currency && scale == stamp.CurrencyScale;
        var results = new List<CampaignRewardCostProposal>();
        foreach (var benefit in terms.Document.Benefits.OrderBy(b => b.BenefitId))
        {
            var id = benefit.BenefitId;
            var money = Dimension.Known(0); var gift = Dimension.Known(0); var ship = Dimension.Known(0);
            var deferred = Dimension.Known(0); var points = Dimension.Known(0);
            bool supported = false;

            if (CampaignRewardGoodsPolicy.Supports(benefit))
            {
                supported = true;
                var rows = goods[id].ToArray();
                money = rows.Length == 1 && rows[0].Calculation is { } c && IsKnown(rows[0].Status)
                    && scopeProved && ExactCurrency(c.Currency, c.CurrencyScale)
                    ? Goods(c.DiscountMinor, c.Lines, paid) : Dimension.Unknown();
            }
            else if (benefit.Form == CampaignContractRules.Tiered)
            {
                supported = true;
                if (benefit.Tiers.Any(t => t.Components.Count > 0))
                {
                    var rows = tiers[id].ToArray();
                    money = rows.Length == 1 && rows[0].Calculation is { } c && IsKnown(rows[0].Status)
                        && scopeProved && c.Tier.BenefitId == id && ExactCurrency(c.Currency, c.CurrencyScale)
                        ? Tier(c, paid) : Dimension.Unknown();
                }
            }
            else if (CampaignRewardEconomicBundlePolicy.Supports(benefit))
            {
                supported = true;
                var rows = bundles[id].ToArray();
                money = rows.Length == 1 && rows[0].Calculation is { } c && IsKnown(rows[0].Status)
                    && scopeProved && ExactCurrency(c.Currency, c.CurrencyScale)
                    ? Goods(c.DiscountMinor, c.Lines, paid) : Dimension.Unknown();
            }
            else if (CampaignRewardSetPriceScopedPolicy.Supports(benefit))
            {
                supported = true;
                var rows = set[id].ToArray();
                money = rows.Length == 1 && rows[0].Calculation is { } c && IsKnown(rows[0].Status)
                    && scopeProved && ExactCurrency(c.Currency, c.CurrencyScale)
                    ? Goods(c.DiscountMinor, c.Lines, paid) : Dimension.Unknown();
            }

            if (CampaignRewardGiftPolicy.Supports(benefit))
            {
                supported = true;
                var rows = gifts[id].ToArray();
                gift = rows.Length == 1 && rows[0].Calculation is { } c && IsKnown(rows[0].Status)
                    && scopeProved ? Gift(c, stamp) : Dimension.Unknown();
            }
            else if (CampaignRewardGiftPolicy.SupportsChoice(benefit))
            {
                supported = true;
                var rows = choices[id].ToArray();
                gift = rows.Length == 1 && rows[0].Calculation is { } c
                    && rows[0].Status == CampaignRewardGiftChoiceStatus.Selected && scopeProved
                    ? Gift(c, stamp) : Dimension.Unknown();
            }
            if (CampaignRewardShippingPolicy.Supports(benefit))
            {
                supported = true;
                var rows = shipping[id].ToArray();
                ship = rows.Length == 1 && rows[0].Calculation is { } c && IsKnown(rows[0].Status)
                    && CampaignRewardDeferredBasisPolicy.MatchesScope(rows[0].Scope, stamp) && scopeProved
                    ? Shipping(c, stamp, paid) : UnknownDeferred(rows.Select(p => p.Status).ToArray());
            }
            if (CampaignRewardCreditPolicy.Supports(benefit))
            {
                supported = true;
                var rows = credit[id].ToArray();
                deferred = rows.Length == 1 && rows[0].Calculation is { } c && IsKnown(rows[0].Status)
                    && CampaignRewardDeferredBasisPolicy.MatchesScope(rows[0].Scope, stamp) && scopeProved
                    ? Credit(c, paid) : UnknownDeferred(rows.Select(p => p.Status).ToArray());
            }
            if (CampaignRewardLoyaltyPolicy.Supports(benefit))
            {
                supported = true;
                var rows = loyalty[id].ToArray();
                points = rows.Length == 1 && rows[0].Calculation is { } c && IsKnown(rows[0].Status)
                    && CampaignRewardDeferredBasisPolicy.MatchesScope(rows[0].Scope, stamp) && scopeProved
                    && c.AwardPoints >= 0 && NetMatches(c.Merchandise, paid)
                    && (c.AwardPoints == 0
                        ? c.FundingStatus == CampaignRewardLoyaltyFundingStatus.NotRequiredForZeroAward
                        : c.FundingStatus == CampaignRewardLoyaltyFundingStatus.OwnerValuationUnproved)
                    ? Dimension.Known(c.AwardPoints) : UnknownDeferred(rows.Select(p => p.Status).ToArray());
            }
            if (!supported)
                money = Dimension.Unknown(CampaignRewardDeferredStatus.Invalid);
            var dimensions = new[] { money, ship, gift, deferred, points };
            var status = dimensions.Any(d => d.Status == CampaignRewardDeferredStatus.Invalid) ? CampaignRewardDeferredStatus.Invalid
                : dimensions.Any(d => d.Status == CampaignRewardDeferredStatus.Blocked) ? CampaignRewardDeferredStatus.Blocked
                : dimensions.Any(d => d.Status == CampaignRewardDeferredStatus.PendingNetBasis) ? CampaignRewardDeferredStatus.PendingNetBasis
                : dimensions.Any(d => d.Amount is > 0) ? CampaignRewardDeferredStatus.Calculated : CampaignRewardDeferredStatus.NoAward;
            var vector = new CampaignRewardCostVector(money.Amount, ship.Amount, gift.Amount, deferred.Amount, points.Amount);
            var portions = Array.AsReadOnly(dimensions.SelectMany(d => d.Portions).ToArray());
            var funding = status is CampaignRewardDeferredStatus.Invalid or CampaignRewardDeferredStatus.Blocked
                or CampaignRewardDeferredStatus.PendingNetBasis
                ? CampaignRewardFundingPolicy.Blocked(marketplace, "FUNDING_COST_UNPROVED", plans.Resolve(id)?.PlanId,
                    CampaignRewardLoyaltyPolicy.Supports(benefit) ? "GATE-LOYALTY-PROGRAM-FUNDING"
                    : CampaignRewardShippingPolicy.Supports(benefit) ? "GATE-SHIPPING-QUOTE-SCOPE"
                    : CampaignRewardCreditPolicy.Supports(benefit) ? "GATE-CREDIT-REDEMPTION-RELEASE" : null)
                : CampaignRewardFundingPolicy.Calculate(terms, benefit, plans, metadata, facts, marketplace, vector, portions);
            results.Add(new(stamp, id, status, status switch
            {
                CampaignRewardDeferredStatus.Invalid => "COST_TERMS_INVALID",
                CampaignRewardDeferredStatus.Blocked => "COST_PROVENANCE_UNPROVED",
                CampaignRewardDeferredStatus.PendingNetBasis => "COST_PENDING_NET_BASIS",
                CampaignRewardDeferredStatus.NoAward => "NO_POSITIVE_COST",
                _ => "INDEPENDENT_COST_NOT_ADMITTED"
            }, vector, portions, funding));
        }
        return results.AsReadOnly();
    }

    private static bool IsKnown(CampaignRewardGoodsStatus status) =>
        status is CampaignRewardGoodsStatus.Calculated or CampaignRewardGoodsStatus.NoAward;
    private static bool IsKnown(CampaignRewardDeferredStatus status) =>
        status is CampaignRewardDeferredStatus.Calculated or CampaignRewardDeferredStatus.NoAward;

    private static Dimension UnknownDeferred(IReadOnlyList<CampaignRewardDeferredStatus> statuses) =>
        Dimension.Unknown(statuses.Count == 1 && (statuses[0] is CampaignRewardDeferredStatus.PendingNetBasis
            or CampaignRewardDeferredStatus.Invalid) ? statuses[0] : CampaignRewardDeferredStatus.Blocked);

    private static bool PaidMatches(IReadOnlyDictionary<Guid, Paid> paid, Guid line, Guid seller, Guid price, long basis) =>
        paid.TryGetValue(line, out var p) && p.SellerId == seller && p.PriceId == price && p.BaseMinor == basis;

    private static Dimension Goods(long total, IReadOnlyList<CampaignRewardGoodsLine> lines, IReadOnlyDictionary<Guid, Paid> paid)
    {
        if (lines.Count != paid.Count || lines.Select(l => l.LineId).Distinct().Count() != paid.Count
            || lines.Any(l => !PaidMatches(paid, l.LineId, l.SellerId, l.PriceId, l.OriginalBaseMinor)
                || l.PreBenefitMinor > l.OriginalBaseMinor
                || !CampaignRewardMath.TrySubtractMinor(l.PreBenefitMinor, l.DiscountMinor, out var after)
                || after != l.RemainingMinor)
            || !CampaignRewardMath.TrySumMinor(lines.Select(l => l.DiscountMinor), out var sum) || sum != total)
            return Dimension.Unknown();
        return Dimension.Known(total, Array.AsReadOnly(lines.Where(l => l.DiscountMinor > 0).OrderBy(l => l.LineId)
            .Select(l => new CampaignRewardCostPortion(CampaignRewardCostDimension.Merchandise, l.DiscountMinor,
                l.SellerId, l.LineId, l.PriceId)).ToArray()));
    }

    private static Dimension Tier(CampaignRewardTierScopedCalculation c, IReadOnlyDictionary<Guid, Paid> paid)
    {
        if (c.Lines.Count != paid.Count || c.Lines.Select(l => l.LineId).Distinct().Count() != paid.Count
            || c.Lines.Any(l => !PaidMatches(paid, l.LineId, l.SellerId, l.PriceId, l.BasisMinor)
                || !CampaignRewardMath.TrySubtractMinor(l.BasisMinor, l.DiscountMinor, out var after)
                || after != l.PostBenefitMinor)
            || !CampaignRewardMath.TrySumMinor(c.Lines.Select(l => l.DiscountMinor), out var sum) || sum != c.Tier.ProposedMoneyMinor)
            return Dimension.Unknown();
        var byComponent = new Dictionary<(Guid TierId, Guid ComponentId), long>();
        foreach (var tier in c.Tier.ReachedTiers)
            foreach (var component in tier.Components)
                if (!byComponent.TryAdd((tier.TierId, component.ComponentId), component.ActualMinor)) return Dimension.Unknown();
        var shares = new List<CampaignRewardCostPortion>();
        var byLine = c.ComponentLines.ToLookup(l => l.LineId);
        var componentSums = new Dictionary<(Guid TierId, Guid ComponentId), long>();
        var keys = new HashSet<(Guid TierId, Guid ComponentId, Guid LineId)>();
        foreach (var row in c.ComponentLines)
        {
            var key = (row.TierId, row.ComponentId);
            if (row.Minor <= 0 || !byComponent.ContainsKey(key) || !paid.TryGetValue(row.LineId, out var p)
                || !keys.Add((row.TierId, row.ComponentId, row.LineId))
                || !CampaignRewardMath.TryAddMinor(componentSums.GetValueOrDefault(key), row.Minor, out var next))
                return Dimension.Unknown();
            componentSums[key] = next;
            shares.Add(new(CampaignRewardCostDimension.Merchandise, row.Minor, p.SellerId,
                row.LineId, p.PriceId, row.TierId, row.ComponentId));
        }
        if (byComponent.Any(kv => kv.Value != componentSums.GetValueOrDefault(kv.Key))
            || c.Lines.Any(l => !CampaignRewardMath.TrySumMinor(byLine[l.LineId].Select(r => r.Minor), out var amount)
                || amount != l.DiscountMinor)) return Dimension.Unknown();
        return Dimension.Known(sum, Array.AsReadOnly(shares.OrderBy(p => p.TierId)
            .ThenBy(p => p.ComponentId).ThenBy(p => p.LineId).ToArray()));
    }

    private static Dimension Gift(CampaignRewardGiftCalculation c, CampaignRewardScopeStamp stamp)
    {
        if (c.RevisionId != stamp.RevisionId || c.TermsFingerprint != stamp.TermsFingerprint
            || c.Currency != stamp.Currency || c.CurrencyScale != stamp.CurrencyScale
            || c.MatchedLineIds.Count != stamp.MatchedLineIds.Count
            || !c.MatchedLineIds.ToHashSet().SetEquals(stamp.MatchedLineIds)
            || c.Rows.Select(r => (r.TierId, r.RowId)).Distinct().Count() != c.Rows.Count
            || c.Rows.Any(r => r.SupplierPartyId == Guid.Empty || r.RowId == Guid.Empty || r.EffectiveCommitmentId == Guid.Empty)
            || !CampaignRewardMath.TrySumMinor(c.Rows.Select(r => r.ProposedCostMinor), out var sum)
            || sum != c.ProposedCostMinor) return Dimension.Unknown();
        return Dimension.Known(sum, Array.AsReadOnly(c.Rows.Where(r => r.ProposedCostMinor > 0)
            .OrderBy(r => r.TierId).ThenBy(r => r.RowId).Select(r =>
                new CampaignRewardCostPortion(CampaignRewardCostDimension.GiftCost, r.ProposedCostMinor,
                    r.SupplierPartyId, TierId: r.TierId, Gift: r)).ToArray()));
    }

    private static Dimension Shipping(CampaignRewardShippingCalculation c, CampaignRewardScopeStamp stamp,
        IReadOnlyDictionary<Guid, Paid> paid)
    {
        var groups = new HashSet<Guid>();
        var lines = new HashSet<Guid>();
        foreach (var g in c.Groups)
            if (g.Charge.CartId != stamp.CartId || g.Charge.CartVersion != stamp.CartVersion
                || g.Charge.Currency != stamp.Currency || g.Charge.CurrencyScale != stamp.CurrencyScale
                || g.Charge.GroupId == Guid.Empty || !groups.Add(g.Charge.GroupId)
                || g.Charge.SellerId == Guid.Empty || g.PaidLineIds.Count == 0
                || g.PaidLineIds.Any(id => !lines.Add(id) || !paid.TryGetValue(id, out var p) || p.SellerId != g.Charge.SellerId)
                || !CampaignRewardMath.TrySubtractMinor(g.Charge.ChargeMinor, g.DiscountMinor, out _))
                return Dimension.Unknown();
        if (!CampaignRewardMath.TrySumMinor(c.Groups.Select(g => g.DiscountMinor), out var sum) || sum != c.DiscountMinor
            || !CampaignRewardMath.TrySumMinor(c.Groups.Select(g => g.Charge.ChargeMinor), out var fee) || fee != c.EligibleChargeMinor)
            return Dimension.Unknown();
        return Dimension.Known(sum, Array.AsReadOnly(c.Groups.Where(g => g.DiscountMinor > 0).OrderBy(g => g.Charge.GroupId)
            .Select(g => new CampaignRewardCostPortion(CampaignRewardCostDimension.Shipping, g.DiscountMinor,
                g.Charge.SellerId, Shipping: g.Charge)).ToArray()));
    }

    private static bool NetMatches(CampaignRewardNetMerchandise net, IReadOnlyDictionary<Guid, Paid> paid) =>
        net.SelectedPlanId != Guid.Empty && CampaignRewardDeferredBasisPolicy.ValidFingerprint(net.SelectedPlanFingerprint)
        && net.Lines.Count == paid.Count && net.Lines.Select(l => l.LineId).Distinct().Count() == paid.Count
        && net.Lines.All(l => PaidMatches(paid, l.LineId, l.SellerId, l.PriceId, l.BaseMinor)
            && CampaignRewardMath.TrySubtractMinor(l.BaseMinor, l.DirectDiscountMinor, out var after) && after == l.NetMinor)
        && CampaignRewardMath.TrySumMinor(net.Lines.Select(l => l.BaseMinor), out var gross) && gross == net.BaseMinor
        && CampaignRewardMath.TrySumMinor(net.Lines.Select(l => l.DirectDiscountMinor), out var discounts) && discounts == net.DirectDiscountMinor
        && CampaignRewardMath.TrySumMinor(net.Lines.Select(l => l.NetMinor), out var total) && total == net.NetMinor;

    private static Dimension Credit(CampaignRewardCreditCalculation c, IReadOnlyDictionary<Guid, Paid> paid)
    {
        if (!NetMatches(c.Merchandise, paid) || !CampaignRewardMath.IsMinor(c.DeferredCreditMinor)
            || c.DeferredCreditMinor > c.Merchandise.NetMinor) return Dimension.Unknown();
        if (c.DeferredCreditMinor == 0) return Dimension.Known(0);
        var sellers = c.Merchandise.Lines.Where(l => l.NetMinor > 0).Select(l => l.SellerId).Distinct().ToArray();
        // Actual credit allocation across different sellers is an unresolved owner
        // contract. Keep face amount diagnostic, but do not invent seller shares.
        if (sellers.Length != 1) return new(c.DeferredCreditMinor, CampaignRewardDeferredStatus.Blocked, []);
        return Dimension.Known(c.DeferredCreditMinor,
            [new(CampaignRewardCostDimension.DeferredCredit, c.DeferredCreditMinor, sellers[0])]);
    }
}
