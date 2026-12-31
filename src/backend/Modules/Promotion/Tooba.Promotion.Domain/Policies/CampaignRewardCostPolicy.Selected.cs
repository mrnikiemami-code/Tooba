using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>سیاست محاسبه هزینه و سهم مزیت.</summary>
public static partial class CampaignRewardCostPolicy
{
    /// <summary>Project actual fresh selected steps (not independent diagnostics) to the
    /// same S13 cost dimensions. Typed tier/component and gift commitment attribution
    /// survive the selected residual scope and full-line restoration.</summary>
    internal static IReadOnlyList<CampaignSelectedBenefitCost>? ProjectSelected(CampaignSelectedMerchandiseCampaign source,
        CampaignRewardScopeStamp stamp, CampaignSelectedMerchandiseScope full,
        IEnumerable<CampaignSelectedMerchandiseStep> merchandise, IEnumerable<CampaignSelectedGiftStep> gifts,
        IEnumerable<CampaignSelectedShippingStep> shipping, IEnumerable<CampaignSelectedDeferredStep> deferred,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var terms = source.Terms;
        var candidate = source.Candidate;
        if (!CampaignRewardDeferredBasisPolicy.MatchesTerms(stamp, terms) || full.CandidateId != candidate.Id) return null;
        var paid = Index(full.Original, budget, token);
        if (paid is null || paid.Count != stamp.MatchedLineIds.Count || !paid.Keys.ToHashSet().SetEquals(stamp.MatchedLineIds))
            return null;
        var moneyRows = merchandise.ToDictionary(s => s.Id.BenefitId);
        var giftRows = gifts.ToDictionary(s => s.Id.BenefitId);
        var shipRows = shipping.ToDictionary(s => s.Id.BenefitId);
        var deferredRows = deferred.ToDictionary(s => s.Id.BenefitId);
        var output = new List<CampaignSelectedBenefitCost>();
        budget.ChargeWork(terms.Document.Benefits.Count);
        CampaignCompositionInputFreeze.ChargeSort(terms.Document.Benefits.Count, budget);
        foreach (var b in terms.Document.Benefits.OrderBy(b => b.BenefitId))
        {
            token.ThrowIfCancellationRequested();
            var id = new CampaignSelectedBenefitId(candidate.Id, b.BenefitId);
            Dimension money = Dimension.Known(0), gift = Dimension.Known(0), ship = Dimension.Known(0),
                credit = Dimension.Known(0), points = Dimension.Known(0);
            bool tier = b.Form == CampaignContractRules.Tiered;
            bool supported = false;
            if (tier || CampaignRewardGoodsPolicy.Supports(b) || CampaignRewardSetPriceScopedPolicy.Supports(b)
                || CampaignRewardEconomicBundlePolicy.Supports(b))
            {
                supported = true;
                if (!moneyRows.Remove(b.BenefitId, out var step) || step.Id != id) return null;
                budget.ChargeWork(step.Lines.Count);
                CampaignCompositionInputFreeze.ChargeSort(step.Lines.Count, budget);
                money = Goods(step.DiscountMinor, step.Lines, paid);
                if (tier)
                {
                    if (step.Tier?.Calculation is not { } calc || step.ArithmeticScope is not { } actual
                        || actual.CandidateId != candidate.Id || actual.MerchandiseFingerprint != full.MerchandiseFingerprint
                        || actual.Original.Currency != full.Original.Currency) return null;
                    var scopePaid = Index(actual.Original, budget, token);
                    if (scopePaid is null || scopePaid.Any(p => !paid.TryGetValue(p.Key, out var row)
                        || row.SellerId != p.Value.SellerId || row.PriceId != p.Value.PriceId || row.BaseMinor < p.Value.BaseMinor))
                        return null;
                    budget.ChargeWork((long)calc.Lines.Count + calc.ComponentLines.Count + calc.Tier.ReachedTiers.Count);
                    foreach (var reached in calc.Tier.ReachedTiers) budget.ChargeWork(reached.Components.Count);
                    CampaignCompositionInputFreeze.ChargeSort(calc.ComponentLines.Count, budget);
                    var tierPortions = Tier(calc, scopePaid);
                    var lineDiscounts = calc.Lines.ToDictionary(l => l.LineId, l => l.DiscountMinor);
                    if (money.Amount != tierPortions.Amount || tierPortions.Status is not (CampaignRewardDeferredStatus.Calculated or CampaignRewardDeferredStatus.NoAward)
                        || step.Lines.Any(l => l.DiscountMinor != lineDiscounts.GetValueOrDefault(l.LineId))) return null;
                    money = tierPortions;
                }
            }
            if (CampaignRewardGiftPolicy.Supports(b) || CampaignRewardGiftPolicy.SupportsChoice(b))
            {
                supported = true;
                if (!giftRows.Remove(b.BenefitId, out var step) || step.Id != id) return null;
                var calc = step.Recalculation.Calculation;
                var actual = step.Recalculation.ArithmeticScope;
                budget.ChargeWork((long)calc.Rows.Count + calc.MatchedLineIds.Count + actual.RemainingByLine.Count);
                CampaignCompositionInputFreeze.ChargeSort(calc.Rows.Count, budget);
                if (actual.CandidateId != candidate.Id || actual.MerchandiseFingerprint != full.MerchandiseFingerprint
                    || actual.Original.Currency != full.Original.Currency || actual.RemainingByLine.Keys.Any(l => !paid.ContainsKey(l)))
                    return null;
                // Residual gift arithmetic can legitimately exclude consumed paid lines.
                // Use its actual proved matched scope rather than re-inflating it to the campaign gross.
                gift = Gift(calc, stamp with { MatchedLineIds = actual.RemainingByLine.Keys.ToArray() });
            }
            if (CampaignRewardShippingPolicy.Supports(b))
            {
                supported = true;
                if (!shipRows.Remove(b.BenefitId, out var step) || step.Id != id
                    || step.Proposal.Calculation is not { } calc
                    || !CampaignRewardDeferredBasisPolicy.MatchesScope(step.Proposal.Scope, stamp)) return null;
                budget.ChargeWork(calc.Groups.Count);
                foreach (var row in calc.Groups) budget.ChargeWork(row.PaidLineIds.Count);
                CampaignCompositionInputFreeze.ChargeSort(calc.Groups.Count, budget);
                ship = Shipping(calc, stamp, paid);
            }
            if (CampaignRewardCreditPolicy.Supports(b) || CampaignRewardLoyaltyPolicy.Supports(b))
            {
                supported = true;
                if (!deferredRows.Remove(b.BenefitId, out var step) || step.Id != id
                    || !CampaignRewardDeferredBasisPolicy.MatchesScope(step.Scope, stamp)
                    || step.Net.Lines.Any(l => !full.RemainingByLine.TryGetValue(l.LineId, out var balance) || l.NetMinor != balance))
                    return null;
                budget.ChargeWork(step.Net.Lines.Count);
                if (CampaignRewardCreditPolicy.Supports(b))
                {
                    if (step.Credit is not { } award || step.Loyalty is not null) return null;
                    credit = CreditAmounts(step.Net, award.AwardMinor, paid);
                }
                else
                {
                    if (step.Loyalty is not { } award || step.Credit is not null || !NetAmountsMatch(step.Net, paid)
                        || award.AwardPoints < 0 || (award.AwardPoints == 0
                            ? award.FundingStatus != CampaignRewardLoyaltyFundingStatus.NotRequiredForZeroAward
                            : award.FundingStatus != CampaignRewardLoyaltyFundingStatus.OwnerValuationUnproved)) return null;
                    points = Dimension.Known(award.AwardPoints);
                }
            }
            var dimensions = new[] { money, ship, gift, credit, points };
            if (!supported || dimensions.Any(d => d.Amount is null || d.Status is not
                (CampaignRewardDeferredStatus.Calculated or CampaignRewardDeferredStatus.NoAward))) return null;
            var vector = new CampaignRewardCostVector(money.Amount, ship.Amount, gift.Amount, credit.Amount, points.Amount);
            var portions = dimensions.SelectMany(d => d.Portions).ToArray();
            budget.ChargePayload(96L * portions.Length);
            output.Add(new(id, vector, Array.AsReadOnly(portions)));
        }
        return moneyRows.Count == 0 && giftRows.Count == 0 && shipRows.Count == 0 && deferredRows.Count == 0
            ? output.AsReadOnly() : null;
    }

    private static Dictionary<Guid, Paid>? Index(CampaignRewardPaidMoneyBasis basis, ICampaignCompositionWorkBudget budget,
        CancellationToken token)
    {
        var paid = new Dictionary<Guid, Paid>();
        foreach (var group in basis.Groups)
            foreach (var line in group.Lines)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1); budget.ChargePayload(48);
                if (!paid.TryAdd(line.LineId, new(group.Key.SellerId, group.Key.Price.PriceId, line.BaseMinor))) return null;
            }
        return paid;
    }
}
