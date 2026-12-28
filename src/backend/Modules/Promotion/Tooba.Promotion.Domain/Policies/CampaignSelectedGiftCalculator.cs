using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>One pure selected gift arithmetic adapter. The future ordered gift phase must
/// derive its scope from the actual paid ledger and prove paid/grant exclusivity and gates.
/// This adapter alone cannot admit a combination or create a claim.</summary>
internal static class CampaignSelectedGiftCalculator
{
    internal static CampaignSelectedGiftResult Calculate(CampaignSelectedMerchandiseBasis basis,
        CampaignSelectedMerchandiseCampaign source, Guid benefitId, CampaignSelectedMerchandiseScope scope,
        CampaignRewardCandidateFacts ownerFacts, CampaignRewardGiftChoiceRequest? choice,
        CampaignSelectedMerchandiseStep? tierStep, int channel,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var candidate = source.Candidate;
        var terms = source.Terms;
        if (scope.CandidateId != candidate.Id || scope.MerchandiseFingerprint != basis.MerchandiseFingerprint
            || terms.CampaignId != candidate.Id.CampaignId || terms.RevisionId != candidate.Id.RevisionId
            || terms.TermsFingerprint != candidate.TermsFingerprint || terms.SellerPartyId != candidate.SellerPartyId
            || terms.Document.Currency != basis.Money.Currency.Code || terms.CurrencyScale != basis.Money.Currency.Scale
            || scope.Original.Currency != basis.Money.Currency || candidate.Currency != basis.Money.Currency
            || ownerFacts.CurrencyScale != terms.CurrencyScale || ownerFacts.RoundingMode != basis.OwnerRounding
            || scope.Original.TotalMinor != scope.TotalRemainingMinor || scope.RemainingByLine.Count == 0)
            return Unproved();
        budget.ChargeWork((long)candidate.BenefitIds.Count + terms.Document.Benefits.Count
            + candidate.MatchedLineIds.Count + candidate.AuthorizedPaidSellers.Count + scope.RemainingByLine.Count);
        if (!candidate.BenefitIds.Contains(benefitId)) return Unproved();
        var benefits = terms.Document.Benefits.Where(b => b.BenefitId == benefitId).ToArray();
        if (benefits.Length != 1) return Unproved();
        var benefit = benefits[0];
        bool isChoice = CampaignRewardGiftPolicy.SupportsChoice(benefit);
        if (!isChoice && !CampaignRewardGiftPolicy.Supports(benefit)) return Unproved();
        var matched = candidate.MatchedLineIds.ToHashSet();
        var sellers = candidate.AuthorizedPaidSellers.ToHashSet();
        if (scope.RemainingByLine.Keys.Any(id => !matched.Contains(id))
            || scope.Original.Groups.Any(g => !sellers.Contains(g.Key.SellerId))) return Unproved();
        var ids = scope.RemainingByLine.Keys.ToArray();
        if (!CampaignRewardGoodsScope.TryCreate(scope.Original, ids, candidate.SellerPartyId,
            scope.RemainingByLine, out var proved) || proved is null || proved.Remaining != proved.OriginalBase)
            return Unproved();

        var id = new CampaignSelectedBenefitId(candidate.Id, benefitId);
        CampaignRewardTierProposal[] tiers = [];
        bool reusesTier = false;
        if (benefit.Form == CampaignContractRules.Tiered)
        {
            // Exact same object from the fresh ordered merchandise stage; do not accept
            // a standalone tier or calculate reach on the later gift/payable balance.
            if (tierStep?.Id != id || tierStep.Family != CampaignSelectedMerchandiseFamily.Tier
                || !ReferenceEquals(tierStep.TierGiftArithmeticScope, scope)
                || tierStep.Tier is not { Calculation: not null } tier
                || tier.Calculation.Tier.BenefitId != benefitId
                || tier.Calculation.Tier.EligibleBaseMinor != scope.TotalRemainingMinor
                || tier.Calculation.Tier.ProposedMoneyMinor != tierStep.DiscountMinor) return Unproved();
            tiers = [tier];
            reusesTier = tierStep.DiscountMinor > 0;
        }
        else if (tierStep is not null) return Unproved();

        // The owner proof supplies actual immutable bindings and stock. Replace ONLY the
        // independent paid basis with the ledger-proved available arithmetic scope.
        budget.ChargeWork((long)terms.Gifts.Count + (ownerFacts.Gifts?.Count ?? 0)
            + (ownerFacts.GiftSupply?.Count ?? 0) + (ownerFacts.PaidOfferDemand?.Count ?? 0)
            + (ownerFacts.EligiblePartnerIds?.Count ?? 0) + terms.Document.FundingPlans.Count);
        foreach (var g in terms.Gifts) budget.ChargeWork(g.Shares.Count);
        foreach (var g in ownerFacts.Gifts ?? []) budget.ChargeWork((long)g.Original.Shares.Count + g.Effective.Shares.Count);
        foreach (var row in ownerFacts.GiftSupply ?? [])
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(row.Components.Count);
            budget.ChargePayload(128L * row.Components.Count);
            CampaignCompositionInputFreeze.ChargeSort(row.Components.Count, budget);
        }
        foreach (var t in benefit.Tiers)
            budget.ChargeWork(1L + t.Gifts.Count + t.Components.Count + t.Caps.Count);
        var target = terms with { Document = terms.Document with { Benefits = [benefit] } };
        var facts = ownerFacts with { PaidMoneyBasis = scope.Original };
        var marketplace = basis.Scope.Edition == ToobaEdition.Marketplace;
        CampaignRewardGiftCalculation calculation;
        IReadOnlyList<string> gates;
        if (isChoice)
        {
            if (choice is null) return new(CampaignSelectedGiftStatus.ChoiceRequired);
            if (!CampaignRewardGiftPolicy.MatchesChoiceTarget(target, choice) || choice.Selections is not { Count: 1 })
                return Unproved();
            var result = CampaignRewardGiftPolicy.CalculateChoices(target, facts, ids, marketplace,
                basis.Scope.Market, channel, choice);
            if (result.Count != 1 || result[0].Status != CampaignRewardGiftChoiceStatus.Selected
                || result[0].BenefitId != benefitId || result[0].Calculation is not { } selected) return Unproved();
            var selection = choice.Selections[0];
            if (selected.Rows.Count != 1 || selected.Rows[0].RowId != selection.RowId
                || selected.Rows[0].EffectiveCommitmentId != selection.EffectiveCommitmentId
                || selected.Rows[0].CompositionFingerprint != selection.CompositionFingerprint) return Unproved();
            calculation = selected; gates = result[0].ExecutionGates;
        }
        else
        {
            if (choice is not null) return Unproved();
            var result = CampaignRewardGiftPolicy.CalculateIndependent(target, facts, ids, tiers,
                marketplace, basis.Scope.Market, channel);
            if (result.Count != 1 || result[0].BenefitId != benefitId
                || result[0].Status is not (CampaignRewardGoodsStatus.Calculated or CampaignRewardGoodsStatus.NoAward)
                || result[0].Calculation is not { } award || (result[0].Status == CampaignRewardGoodsStatus.NoAward) != (award.Rows.Count == 0))
                return Unproved();
            calculation = award; gates = result[0].ExecutionGates;
        }
        token.ThrowIfCancellationRequested();
        budget.ChargeWork((long)calculation.Rows.Count + calculation.Demand.Count + calculation.MatchedLineIds.Count);
        if (calculation.RevisionId != terms.RevisionId || calculation.TermsFingerprint != terms.TermsFingerprint
            || calculation.Currency != terms.Document.Currency || calculation.CurrencyScale != terms.CurrencyScale
            || calculation.MatchedLineIds.Count != ids.Length || !calculation.MatchedLineIds.ToHashSet().SetEquals(ids)
            || !CampaignRewardMath.IsMinor(calculation.ProposedCostMinor) || calculation.CustomerChargeMinor != 0)
            return Unproved();
        return new(CampaignSelectedGiftStatus.Prepared, new(id, scope, calculation, gates, reusesTier));
    }

    private static CampaignSelectedGiftResult Unproved() => new(CampaignSelectedGiftStatus.Unproved);
}
