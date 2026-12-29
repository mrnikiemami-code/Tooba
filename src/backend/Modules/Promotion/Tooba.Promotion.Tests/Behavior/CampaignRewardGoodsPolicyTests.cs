using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Application.Promotions.Ports;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignRewardGoodsPolicyTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly DateTimeOffset At = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Seller = Id(700);
    private static readonly Guid Unit = Id(701);
    private static readonly Guid Benefit = Id(800);

    private static EligibilityPurchase Purchase(int line, int product, decimal quantity, decimal price,
        int precision = 0, int? offer = null, Guid? seller = null, Guid? unit = null, decimal? step = null, QuantityRoundingMode rounding = QuantityRoundingMode.Nearest)
    {
        var offerId = Id(100 + (offer ?? product));
        var priceId = Id(200 + (offer ?? product));
        var variantId = Id(300 + (offer ?? product));
        var sellerId = seller ?? Seller;
        return new EligibilityPurchase(Id(line), offerId, sellerId, variantId, Id(400 + product),
            quantity, price, price * quantity, null, PriceId: priceId)
        {
            RewardFacts = new(Id(line), new(unit ?? Unit, precision, step, rounding),
                new(offerId, variantId, sellerId, true, false, null), null,
                new(priceId, "Base", "v1", At, null, "IRR", null, null, false))
        };
    }

    private static CampaignRewardPaidMoneyBasis Basis(params EligibilityPurchase[] lines) =>
        Basis(QuantityRoundingMode.Nearest, lines);

    private static CampaignRewardPaidMoneyBasis Basis(QuantityRoundingMode rounding, params EligibilityPurchase[] lines)
    {
        Assert.True(CampaignRewardCurrency.TryCreate("IRR", 0, out var currency));
        Assert.True(CampaignRewardPaidBasisCompiler.TryCompile(currency, rounding,
            rounding, At, lines, out var result, out var blocker), blocker);
        return result!;
    }

    private static BenefitInput Cash(string? fixedMode = null, long? amount = null, int? bps = null,
        long? cap = null, int? repeatCap = null, IReadOnlyList<CombinationItemInput>? combo = null) =>
        new(BenefitId: Benefit, Form: "single", Family: fixedMode is null ? "percentage_off" : "fixed_amount_off",
            TierBasis: null, TierMode: null, QuantityPrecision: null,
            ReceiptMode: fixedMode == "repeating_combination" ? "repeating" : "once", RepeatStep: null,
            RepeatCap: repeatCap, PercentageBps: bps, AmountMinor: amount, FixedMode: fixedMode,
            SetPriceVariant: null, BundleId: null, BundleRevision: null, BundleCompositionMode: null,
            ChooseNCount: null, BundlePriceMinor: null, ChooseCount: null, ShippingDiscountKind: null,
            ShippingMethodScope: null, ShippingPercentageBps: null, ShippingAmountMinor: null, CreditVersion: null,
            CreditKind: null, CreditPercentageBps: null, CreditAmountMinor: null, CreditExpiryKind: null,
            CreditExpiryDays: null, LoyaltyVersion: null, LoyaltyAwardMode: null, LoyaltyFixedPoints: null,
            LoyaltyIncrementMinor: null, LoyaltyPointsPerIncrement: null, GiftItems: [], SetPriceTargets: [],
            CombinationItems: combo ?? [], ShippingMethods: [], Tiers: [],
            Caps: cap is long money ? [new(Benefit, "money", money)] : []);

    private static CampaignRewardGoodsProposal Run(BenefitInput benefit, CampaignRewardPaidMoneyBasis basis,
        IReadOnlyDictionary<Guid, long>? remaining = null, Guid? seller = null) =>
        CampaignRewardGoodsPolicy.Calculate(benefit, basis,
            basis.Groups.SelectMany(g => g.Lines).Select(l => l.LineId).ToArray(), seller ?? Seller, remaining);

    private static CampaignRewardGoodsCalculation Valid(CampaignRewardGoodsProposal proposal, long amount)
    {
        Assert.Equal(amount == 0 ? CampaignRewardGoodsStatus.NoAward : CampaignRewardGoodsStatus.Calculated,
            proposal.Status);
        Assert.True(proposal.RequiresComposition);
        Assert.NotNull(proposal.Calculation);
        var result = proposal.Calculation!;
        Assert.Equal(amount, result.DiscountMinor);
        Assert.Equal(amount, result.Lines.Sum(l => l.DiscountMinor));
        Assert.Equal(result.PreBenefitMinor - amount, result.PostBenefitMinor);
        Assert.All(result.Lines, l => Assert.InRange(l.DiscountMinor, 0L, l.PreBenefitMinor));
        return result;
    }

    [Fact]
    public void Percentage_once_and_fixed_modes_are_not_multiplied_by_line_count()
    {
        var basis = Basis(Purchase(1, 1, 10, 100000), Purchase(2, 1, 5, 100000));
        Valid(Run(Cash(bps: 2000), basis), 300000);
        Valid(Run(Cash("total", 20000), basis), 20000);
        Valid(Run(Cash("per_unit", 20000), basis), 300000);
        Valid(Run(Cash("per_unit", 20000, cap: 0), basis), 0);
        Valid(Run(Cash(bps: 2000), Basis(Purchase(1, 1, 90, 10))), 180);
        var merged = Basis(Purchase(3, 1, 15, 100000));
        Valid(Run(Cash("per_unit", 20000), merged), 300000);
        // Raw per-unit 1.5 twice: compute 3, not two independently rounded 2s.
        var fractional = Basis(Purchase(1, 1, 0.5m, 10, precision: 1),
            Purchase(2, 2, 0.5m, 10, precision: 1));
        Valid(Run(Cash("per_unit", 3), fractional), 3);
    }

    [Fact]
    public void Fixed_total_can_use_only_the_verified_remaining_basis()
    {
        var basis = Basis(Purchase(1, 1, 2, 100), Purchase(2, 2, 1, 100));
        var residual = new Dictionary<Guid, long> { [Id(1)] = 40, [Id(2)] = 0 };
        var calculated = Valid(Run(Cash("total", 100), basis, residual), 40);
        Assert.Equal(300L, calculated.OriginalEligibleBaseMinor);
        Assert.Equal(40L, calculated.PreBenefitMinor);
        Assert.Equal(0L, calculated.Lines.Single(l => l.LineId == Id(2)).DiscountMinor);
        Assert.Equal(CampaignRewardGoodsStatus.Blocked,
            Run(Cash("total", 100), basis, new Dictionary<Guid, long> { [Id(1)] = 40 }).Status);
        Assert.Equal(CampaignRewardGoodsStatus.Blocked, Run(Cash("total", 100), basis, seller: Id(999)).Status);
    }

    private static CombinationItemInput[] Requirements() =>
        [new(Id(810), Id(401), 2), new(Id(811), Id(402), 3), new(Id(812), Id(403), 1)];

    [Fact]
    public void Complete_combination_caps_and_missing_product_never_reward_extras()
    {
        var basis = Basis(Purchase(1, 1, 2, 300000), Purchase(2, 1, 4, 300000),
            Purchase(3, 2, 7, 300000), Purchase(4, 3, 4, 300000),
            Purchase(5, 4, 100, 999999));
        var benefit = Cash("repeating_combination", 500000, combo: Requirements());
        var result = Valid(Run(benefit, basis), 1000000);
        Assert.Equal(2L, result.Repetitions!.Value);
        Assert.Equal(new long[] { 2, 2, 6, 2, 0 }, result.Lines.Select(l => l.ConsumedQuantityScaled).ToArray());
        Assert.Equal(0L, result.Lines.Single(l => l.LineId == Id(5)).DiscountMinor);
        Valid(Run(benefit with { RepeatCap = 1 }, basis), 500000);
        var moneyCap = Valid(Run(Cash("repeating_combination", 500000, cap: 750000, combo: Requirements()), basis), 500000);
        Assert.True(moneyCap.MoneyCapApplied);
        Assert.Equal(1L, moneyCap.Repetitions!.Value);
        Valid(Run(benefit, Basis(Purchase(1, 1, 6, 300000), Purchase(4, 3, 4, 300000))), 0);
    }

    [Fact]
    public void Combination_saving_is_limited_to_consumed_base_and_uses_stable_offer_order()
    {
        var benefit = Cash("repeating_combination", 500000, combo: [new(Id(810), Id(401), 1), new(Id(811), Id(402), 1)]);
        // Two offers for the first product; only the first stable Offer is consumed.
        var basis = Basis(Purchase(2, 1, 10, 900000, offer: 10), Purchase(1, 1, 1, 10, offer: 1),
            Purchase(3, 2, 1, 20));
        var result = Valid(Run(benefit, basis), 30);
        Assert.True(result.BaseCapped);
        Assert.Equal(0L, result.Lines.Single(l => l.LineId == Id(2)).DiscountMinor);
        Assert.Equal(30L, result.Lines.Where(l => l.ConsumedQuantityScaled > 0).Sum(l => l.DiscountMinor));
        var reverse = Basis(Purchase(3, 2, 1, 20), Purchase(1, 1, 1, 10, offer: 1),
            Purchase(2, 1, 10, 900000, offer: 10));
        Assert.Equal(result.Lines.ToArray(), Valid(Run(benefit, reverse), 30).Lines.ToArray());
    }

    [Fact]
    public void Fractional_combination_consumes_actual_accounting_capacity_independent_of_cart_split()
    {
        var benefit = Cash("repeating_combination", 1, combo: [new(Id(810), Id(401), 1)]);
        var rounding = QuantityRoundingMode.Floor;
        var merged = Basis(rounding, Purchase(20, 1, 1.9m, 1, 1, step: 0.1m, rounding: rounding));
        var split = Basis(rounding, Enumerable.Range(1, 10)
            .Select(i => Purchase(i, 1, 0.1m, 1, 1, step: 0.1m, rounding: rounding))
            .Append(Purchase(20, 1, 0.9m, 1, 1, step: 0.1m, rounding: rounding)).ToArray());
        var a = Valid(Run(benefit, merged), 1);
        var b = Valid(Run(benefit, split), 1);
        Assert.Equal(a.Lines.Sum(l => l.ConsumedQuantityScaled), b.Lines.Sum(l => l.ConsumedQuantityScaled));
        Assert.All(b.Lines.Where(l => l.ConsumedQuantityScaled == 0), l => Assert.Equal(0L, l.DiscountMinor));
    }

    [Fact]
    public void Combination_without_award_has_no_consumed_units_or_repetitions()
    {
        var benefit = Cash("repeating_combination", 1, combo: [new(Id(810), Id(401), 1)]);
        var result = Valid(Run(benefit, Basis(Purchase(1, 1, 1, 0))), 0);
        Assert.Equal(0L, result.Repetitions);
        Assert.Equal(1L, result.AvailableRepetitions);
        Assert.Equal(0L, Assert.Single(result.Lines).ConsumedQuantityScaled);
        Assert.True(result.RawMinor.IsZero);
    }

    [Fact]
    public void Invalid_legacy_terms_and_mixed_owner_or_unit_contexts_do_not_return_partial_cash()
    {
        var basis = Basis(Purchase(1, 1, 2, 100), Purchase(2, 2, 3, 200, unit: Id(999)));
        var combo = Cash("repeating_combination", 10, combo: Requirements());
        var blocked = Run(Cash("per_unit", 10), basis);
        Assert.Equal(CampaignRewardGoodsStatus.Blocked, blocked.Status);
        Assert.Null(blocked.Calculation);
        Assert.Equal(CampaignRewardGoodsStatus.Blocked, Run(combo, basis).Status);
        Assert.Equal(CampaignRewardGoodsStatus.Invalid, Run(combo with { RepeatStep = 2 }, basis).Status);
        var crossSeller = Basis(Purchase(1, 1, 2, 100), Purchase(2, 2, 3, 200, seller: Id(999)));
        var result = CampaignRewardGoodsPolicy.Calculate(combo, crossSeller, [Id(1), Id(2)], sellerId: null);
        Assert.Equal(CampaignRewardGoodsStatus.Blocked, result.Status);
        Assert.Null(result.Calculation);
    }

    private static CampaignPolicyScope SelectedScope => new("fixture", ToobaEdition.Marketplace, null, Id(901), "IR");
    private static CampaignRewardWorkBudget SelectedBudget(long work = 100000) => new(new(work, 1000000));
    private static CampaignSelectedMerchandisePreparation PrepareSelected(EligibilityPurchase[] lines,
        QuantityRoundingMode? mode = QuantityRoundingMode.Nearest, int? scale = 0) =>
        CampaignSelectedMerchandiseBasisCompiler.Prepare(SelectedScope, Id(900), 7, At, "IRR", scale, mode,
            lines, SelectedBudget(), default);

    private static CampaignCompositionCandidate SelectedCandidate(CampaignSelectedMerchandiseBasis basis,
        params Guid[] matched) => new(new(Id(9010), Id(9011)), 1, new string('a', 64),
            basis.Money.Currency, Seller, false, [Benefit], matched, [Seller], false, [], [], null);

    [Fact]
    public void Selected_partition_rounds_once_and_subsets_preserve_allocated_original()
    {
        var first = Purchase(1, 1, 0.5m, 3, precision: 1, step: 0.1m);
        var second = Purchase(2, 1, 0.5m, 3, precision: 1, step: 0.1m);
        Assert.Equal(4L, Basis(first).TotalMinor + Basis(second).TotalMinor); // independent S13
        var prepared = PrepareSelected([first, second]);
        Assert.Equal(CampaignSelectedMerchandiseStatus.Prepared, prepared.Status);
        var whole = prepared.Basis!;
        Assert.Equal(3L, whole.Money.TotalMinor);
        Assert.Equal(whole.MerchandiseFingerprint, PrepareSelected([second, first]).Basis!.MerchandiseFingerprint);
        var remaining = CampaignSelectedMerchandiseCalculator.InitialRemaining(whole, SelectedBudget(), default);
        var candidates = new[] { SelectedCandidate(whole, first.LineId), SelectedCandidate(whole, second.LineId) };
        var amounts = new List<long>();
        foreach (var c in candidates)
        {
            Assert.True(CampaignSelectedMerchandiseCalculator.TryProject(whole, c, remaining,
                SelectedBudget(), default, out var scope));
            amounts.Add(scope!.Original.TotalMinor);
            Assert.Single(scope.Original.Groups.Single().Lines);
        }
        Assert.Equal(new long[] { 2, 1 }, amounts);
        Assert.Equal(whole.Money.TotalMinor, amounts.Sum());
        Assert.True(CampaignSelectedMerchandiseCalculator.TryRecalculateCash(whole, candidates[1], Cash(bps: 10000),
            remaining, SelectedBudget(), default, out var cash));
        Assert.Equal(1L, cash!.Proposal.Calculation!.DiscountMinor); // not independently-rounded 2
        Assert.Equal(2L, cash.TotalRemainingMinor);
        Assert.Equal(2L, cash.RemainingByLine[first.LineId]);
        Assert.Equal(1L, remaining[second.LineId]); // source remains immutable
    }

    [Fact]
    public void Selected_cash_recalculation_uses_remaining_not_original_and_preserves_unmatched_money()
    {
        var paid = Purchase(1, 1, 1, 1000);
        var unmatched = Purchase(2, 2, 1, 100);
        var whole = PrepareSelected([paid, unmatched]).Basis!;
        // Fixture of a prior 200-minor reduction; this arithmetic adapter does not
        // establish whether the prior step is allowed or whether its quantity overlaps.
        var remaining = new Dictionary<Guid, long> { [paid.LineId] = 800, [unmatched.LineId] = 100 };
        var candidate = SelectedCandidate(whole, paid.LineId);
        Assert.True(CampaignSelectedMerchandiseCalculator.TryRecalculateCash(whole, candidate, Cash(bps: 1000),
            remaining, SelectedBudget(), default, out var result));
        var calc = result!.Proposal.Calculation!;
        Assert.Equal(1000L, calc.OriginalEligibleBaseMinor);
        Assert.Equal(800L, calc.PreBenefitMinor);
        Assert.Equal(80L, calc.DiscountMinor);
        Assert.Equal(720L, calc.PostBenefitMinor);
        Assert.Equal(820L, result.TotalRemainingMinor);
        Assert.Equal(100L, result.RemainingByLine[unmatched.LineId]);
        Assert.Equal(800L, remaining[paid.LineId]);
        Assert.False(CampaignSelectedMerchandiseCalculator.TryRecalculateCash(whole,
            candidate with { BenefitIds = [Id(42)] }, Cash(bps: 1000), remaining, SelectedBudget(), default, out _));
        Assert.False(CampaignSelectedMerchandiseCalculator.TryProject(whole,
            candidate with { AuthorizedPaidSellers = [Id(42)] }, remaining, SelectedBudget(), default, out _));
        Assert.False(CampaignSelectedMerchandiseCalculator.TryProject(whole,
            candidate with { MatchedLineIds = [paid.LineId, Id(42)] }, remaining, SelectedBudget(), default, out _));
        Assert.False(CampaignSelectedMerchandiseCalculator.TryProject(whole, candidate,
            new Dictionary<Guid, long> { [paid.LineId] = 800 }, SelectedBudget(), default, out _));
        remaining[unmatched.LineId] = 101;
        Assert.False(CampaignSelectedMerchandiseCalculator.TryProject(whole, candidate,
            remaining, SelectedBudget(), default, out _));
    }

    [Fact]
    public void Selected_basis_binds_price_and_scope_and_missing_owner_facts_never_become_zero()
    {
        var p = Purchase(1, 1, 0.5m, 3, precision: 1, step: 0.1m);
        var original = PrepareSelected([p]).Basis!;
        var changed = p with { RewardFacts = p.RewardFacts! with { Price = p.RewardFacts!.Price! with { OwnerVersion = "v2" } } };
        Assert.NotEqual(original.MerchandiseFingerprint, PrepareSelected([changed]).Basis!.MerchandiseFingerprint);
        Assert.Equal(CampaignSelectedMerchandiseStatus.MissingRounding, PrepareSelected([p], mode: null).Status);
        Assert.Equal(CampaignSelectedMerchandiseStatus.MissingCurrency, PrepareSelected([p], scale: null).Status);
        Assert.Equal(CampaignSelectedMerchandiseStatus.UnprovedPaidBasis, PrepareSelected([p with { RewardFacts = null }]).Status);
        Assert.Equal(CampaignSelectedMerchandiseStatus.UnprovedPaidBasis, PrepareSelected([p, p]).Status);
        Assert.Equal(CampaignSelectedMerchandiseStatus.UnprovedPaidBasis,
            PrepareSelected([p with { MerchandiseAmount = 0 }]).Status);
        Assert.Equal(CampaignSelectedMerchandiseStatus.MissingScope,
            CampaignSelectedMerchandiseBasisCompiler.Prepare(null, Id(900), 7, At, "IRR", 0,
                QuantityRoundingMode.Nearest, [p], SelectedBudget(), default).Status);
        Assert.Throws<CampaignRewardResourceLimitException>(() =>
            CampaignSelectedMerchandiseBasisCompiler.Prepare(SelectedScope, Id(900), 7, At, "IRR", 0,
                QuantityRoundingMode.Nearest, [p], SelectedBudget(1), default));
        Assert.ThrowsAny<OperationCanceledException>(() =>
            CampaignSelectedMerchandiseBasisCompiler.Prepare(SelectedScope, Id(900), 7, At, "IRR", 0,
                QuantityRoundingMode.Nearest, [p], SelectedBudget(), new CancellationToken(true)));
    }

    [Fact]
    public void Final_projection_uses_every_paid_line_and_distinguishes_no_candidate_from_unproved_basis()
    {
        var paid = Purchase(1, 1, 1, 1000);
        var other = Purchase(2, 2, 1, 200);
        var h = new CampaignCompositionRevisionHeader(Id(91), Id(90), 1, new string('a', 64),
            "IRR", Seller, "IR", false, false, At, null, At, At, At, null);
        var d = new CampaignCartEligibilityDecision("IRR", h.CampaignId, h.RevisionId, 1, Id(91), Id(92), 1,
            h.TermsFingerprint, true, "TEST", [paid.LineId], [CampaignCartEligibilityReader.MapPurchase(paid)], [], []);
        var seed = new CampaignCompositionCandidateSeed(new(d.CampaignId, d.RevisionId), h, new string('b', 64),
            [Benefit], d.LineIds, [Seller], [], [], [], []);
        var candidate = new CampaignRewardCandidatePreparation(d, "TEST", null, null,
            new(0, QuantityRoundingMode.Nearest, [paid.RewardFacts!], []));
        var partition = new CampaignCompositionPartitionInput("IRR", 0,
            [new(CampaignCartEligibilityReader.MapPurchase(paid), paid.RewardFacts),
                new(CampaignCartEligibilityReader.MapPurchase(other), other.RewardFacts)], [], [seed], [], null);
        var projection = new CampaignCompositionBatchProjection(Id(900), 7, At, SelectedScope, [partition]);
        CampaignSelectedMerchandisePreparation Run(CampaignCompositionBatchProjection input,
            EligibilityPurchase[] rows, QuantityRoundingMode? mode = QuantityRoundingMode.Nearest) =>
            CampaignSelectedMerchandiseProjection.Prepare(input,
                new Dictionary<string, IReadOnlyList<EligibilityPurchase>> { ["IRR"] = rows },
                [candidate], mode, SelectedBudget(), default).Partitions.Single().MerchandisePreparation!;
        Assert.Equal(1200L, Run(projection, [paid, other]).Basis!.Money.TotalMinor);
        Assert.Equal(CampaignSelectedMerchandiseStatus.UnprovedPaidBasis, Run(projection, [paid]).Status);
        Assert.Equal(CampaignSelectedMerchandiseStatus.UnprovedPaidBasis,
            Run(projection, [paid, other with { Quantity = 2 }]).Status);
        Assert.Equal(CampaignSelectedMerchandiseStatus.MissingRounding, Run(projection, [paid, other], null).Status);
        Assert.Equal(CampaignSelectedMerchandiseStatus.NotRequired,
            Run(projection with { Partitions = [partition with { Candidates = [] }] }, [paid, other]).Status);
    }

    private static CampaignCompositionPolicySnapshot StagePolicy(bool fixedFirst = false, bool residual = false, bool tier = false) =>
        CampaignCompositionPolicySnapshotFactory.Create(1, SelectedScope, "TEST-ONLY-APPROVAL", At.AddDays(-1), At.AddDays(1),
            new(CampaignCompetitionScope.CurrencyPartition, 4, CampaignCompositionObjective.MaximizeDirectPayableReduction,
                CampaignCompositionPriority.NoPriority, CampaignCompositionTie.BlockDifferentCommitments,
                CampaignPricePrecedence.SetPriceFirst, CampaignOverlapRule.DisallowSharedQuantity, 0,
                fixedFirst ? [CampaignDiscountFamily.Fixed, CampaignDiscountFamily.Percentage, CampaignDiscountFamily.Tier]
                    : [CampaignDiscountFamily.Percentage, CampaignDiscountFamily.Fixed, CampaignDiscountFamily.Tier],
                residual ? CampaignResidualQuantityRule.ExactUnconsumedNativeScope : CampaignResidualQuantityRule.Unspecified,
                tier ? CampaignTierConsumptionRule.WholeAvailableScopeWithResidualThreshold : CampaignTierConsumptionRule.Unspecified),
            SelectedBudget(), default);

    private static CampaignCompositionAuthorityFacts StageAuthority(CampaignSelectedMerchandiseBasis basis,
        CampaignCompositionPolicySnapshot policy) =>
        new(true, basis.Scope, basis.CartId, basis.CartVersion, basis.Money.Currency, basis.EvaluatedAt,
            new string('b', 64), basis.Money.TotalMinor, policy.Identity, basis.Money.Groups.SelectMany(g =>
                g.Lines.Select(l => new CampaignCompositionResourceAuthority(
                    new(CampaignCompositionResourceKind.PaidLine, g.Key.SellerId, l.LineId,
                        g.Key.Bundle?.BundleId, g.Key.Bundle?.BundleRevision), g.Key.QuantityPrecision,
                    l.ScaledQuantity, "TEST-ONLY-LINE", []))).ToArray());

    private sealed class StageVerifier(string gate) : ICampaignExecutionGateVerifier
    {
        public string GateId => gate;
        public CampaignGateEvidence? Verify(CampaignGateContext c, CampaignCompositionPolicySnapshot policy,
            CancellationToken token) => new(gate, c.CampaignId, c.RevisionId, c.CommercialRevision, c.Scope,
                policy.Identity, "TEST-ONLY-PROOF", policy.EffectiveFrom, policy.EffectiveTo);
    }

    private static CampaignSelectedMerchandiseCampaign StageCampaign(int number, CampaignSelectedMerchandiseBasis basis,
        CampaignCompositionPolicySnapshot policy, Guid line, BenefitInput[] benefits,
        IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof>? proofs = null)
    {
        var id = new CampaignCompositionCandidateId(Id(10000 + number), Id(11000 + number));
        // Test-only evidence. No verifier or approved policy is registered in production.
        var gateIds = CampaignExecutionGateCatalog.AlwaysRequired.Concat(CampaignExecutionGateCatalog.OwnerGates)
            .Concat(CampaignExecutionGateCatalog.LocalProofGates).Distinct(StringComparer.Ordinal).ToArray();
        var gates = CampaignExecutionGatePolicy.Evaluate(new(id.CampaignId, id.RevisionId, 1, basis.Scope,
            policy.Identity, basis.EvaluatedAt), policy, gateIds, gateIds.Select(g => new StageVerifier(g)).ToArray(),
            SelectedBudget(), default);
        var candidate = new CampaignCompositionCandidate(id, 1, new string('a', 64), basis.Money.Currency,
            Seller, true, benefits.Select(b => b.BenefitId).ToArray(), [line], [Seller], true, [], gateIds, gates);
        var terms = new CampaignRewardSnapshotTerms(1, 1, id.CampaignId, id.RevisionId, Seller,
            candidate.TermsFingerprint, Id(12000 + number), Id(13000 + number), 1, 0,
            new("IRR", null, benefits, [], null), false, []);
        return new(candidate, terms, proofs ?? new Dictionary<Guid, CampaignRewardSetPriceMatrixProof>());
    }

    private static (BenefitInput Benefit, IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof> Proofs)
        UnitPrice(EligibilityPurchase p, long special, long? cap = null)
    {
        var benefitId = Id(15000);
        var offer = p.OfferId!.Value;
        var target = new SetPriceTargetInput(Id(15001), offer, special, "IRR");
        var binding = CampaignScopedPriceMatrix.RequireExactTargets(true,
            [new ScopedPriceOfferFact(offer, Seller, (long)p.SalePrice!.Value, "IRR")], [target], "IR", "IRR", Seller);
        var benefit = Cash(bps: 0) with { BenefitId = benefitId, Family = "set_price", PercentageBps = null,
            SetPriceVariant = "unit", SetPriceTargets = [target], SetPriceScopeMode = "items", SetPriceScopeBinding = binding,
            Caps = cap.HasValue ? [new(benefitId, "money", cap.Value)] : [] };
        return (benefit, new Dictionary<Guid, CampaignRewardSetPriceMatrixProof>
            { [benefitId] = new("IR", "IRR", true, [new(offer, Seller)], []) });
    }

    [Fact]
    public void Selected_stage_applies_policy_family_order_and_native_quantity_without_summing_proposals()
    {
        var p = Purchase(1, 1, 2, 500);
        var q = Purchase(2, 2, 1, 1000);
        var r = Purchase(3, 3, 1, 1000);
        var whole = PrepareSelected([p, q, r]).Basis!;
        var policy = StagePolicy(fixedFirst: true);
        var authority = StageAuthority(whole, policy);
        var (unit, proof) = UnitPrice(p, 400, 100);
        var set = StageCampaign(1, whole, policy, p.LineId, [unit], proof);
        var percent = StageCampaign(2, whole, policy, q.LineId, [Cash(bps: 1000)]);
        var fixedAmount = StageCampaign(3, whole, policy, r.LineId, [Cash("total", 70)]);
        var result = CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority,
            [percent, fixedAmount, set], policy, SelectedBudget(), default);
        Assert.Equal(CampaignSelectedMerchandiseStageStatus.Prepared, result.Status);
        var preview = result.Preview!;
        Assert.Equal(new[] { CampaignSelectedMerchandiseFamily.SetPrice, CampaignSelectedMerchandiseFamily.Fixed,
            CampaignSelectedMerchandiseFamily.Percentage }, preview.Steps.Select(s => s.Family));
        Assert.Equal(2730L, preview.RemainingMinor);
        Assert.Equal(900L, preview.RemainingByLine[p.LineId]);
        var first = preview.Steps[0];
        Assert.Equal(100L, first.DiscountMinor);
        Assert.Equal(1L, Assert.Single(first.QuantitySlices).QuantityScaled);
        Assert.Equal(0L, Assert.Single(first.QuantitySlices).OffsetScaled);
        Assert.Equal(400L, Assert.Single(first.SetPrice!.Calculation!.Groups).Selection.SpecialUnitMinor);
        var shuffled = CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority,
            [set, fixedAmount, percent], policy, SelectedBudget(), default).Preview!;
        Assert.Equal(preview.RemainingMinor, shuffled.RemainingMinor);
        Assert.Equal(preview.Steps.Select(s => s.Id), shuffled.Steps.Select(s => s.Id));
    }

    [Fact]
    public void Selected_stage_never_uses_id_order_or_reuses_unproved_partial_quantity()
    {
        var p = Purchase(1, 1, 2, 500);
        var whole = PrepareSelected([p]).Basis!;
        var policy = StagePolicy();
        var authority = StageAuthority(whole, policy);
        var a = StageCampaign(1, whole, policy, p.LineId, [Cash(bps: 1000)]);
        var b = StageCampaign(2, whole, policy, p.LineId, [Cash(bps: 2000)]);
        var same = CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority, [b, a], policy, SelectedBudget(), default);
        Assert.Equal(CampaignSelectedMerchandiseStageReason.SameFamilyOrderUnproved, same.Reason);
        Assert.Null(same.Preview);
        var (unit, proof) = UnitPrice(p, 400, 100);
        var set = StageCampaign(3, whole, policy, p.LineId, [unit], proof);
        var overlap = CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority, [a, set], policy, SelectedBudget(), default);
        Assert.Equal(CampaignSelectedMerchandiseStageReason.ResidualQuantityUnproved, overlap.Reason);
        Assert.Null(overlap.Preview);
        var zero = StageCampaign(4, whole, policy, p.LineId, [Cash(bps: 0)]);
        var fixedAmount = StageCampaign(5, whole, policy, p.LineId, [Cash("total", 50)]);
        var valid = CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority,
            [fixedAmount, zero], policy, SelectedBudget(), default).Preview!;
        Assert.Equal(950L, valid.RemainingMinor);
        Assert.Empty(valid.Steps[0].QuantitySlices); // zero award never consumes quantity
    }

    [Fact]
    public void Selected_stage_missing_authority_tier_quantity_or_budget_produces_no_preview()
    {
        var p = Purchase(1, 1, 1, 1000);
        var whole = PrepareSelected([p]).Basis!;
        var policy = StagePolicy();
        var authority = StageAuthority(whole, policy);
        var a = StageCampaign(1, whole, policy, p.LineId, [Cash(bps: 1000)]);
        CampaignSelectedMerchandiseStageResult Run(CampaignSelectedMerchandiseCampaign c, CampaignCompositionAuthorityFacts auth) =>
            CampaignSelectedPlanCalculator.CalculateMerchandise(whole, auth, [c], policy, SelectedBudget(), default);
        Assert.Equal(CampaignSelectedMerchandiseStageReason.MissingOrStalePolicy,
            Run(a, authority with { CurrentApprovedPolicy = null }).Reason);
        Assert.Equal(CampaignSelectedMerchandiseStageReason.MissingGateEvidence,
            Run(a with { Candidate = a.Candidate with { Gates = null } }, authority).Reason);
        Assert.Null(Run(a, authority with { Resources = [] }).Preview);
        Assert.Null(Run(a with { Terms = a.Terms with { TermsFingerprint = new string('c', 64) } }, authority).Preview);
        var tier = Cash(bps: 0) with { Family = null, Form = CampaignContractRules.Tiered, TierBasis = "spend",
            TierMode = "final", ReceiptMode = null, PercentageBps = null,
            Tiers = [new(Id(16000), "spend", null, null, 1, 2000,
                [new(Id(16001), "percentage", 1000, null)], [], [])] };
        var tierCampaign = StageCampaign(2, whole, policy, p.LineId, [tier]);
        Assert.Equal(CampaignSelectedMerchandiseStageReason.QuantityUnproved, Run(tierCampaign, authority).Reason);
        Assert.Null(Run(tierCampaign, authority).Preview);
        var exhausted = CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority, [a], policy, SelectedBudget(1), default);
        Assert.Equal(CampaignSelectedMerchandiseStageStatus.ResourceLimit, exhausted.Status);
        Assert.Null(exhausted.Preview);
        Assert.ThrowsAny<OperationCanceledException>(() => CampaignSelectedPlanCalculator.CalculateMerchandise(
            whole, authority, [a], policy, SelectedBudget(), new CancellationToken(true)));
    }

    [Fact]
    public void Selected_economic_bundle_reprices_only_complete_native_packs_and_preserves_other_lines()
    {
        var p = Purchase(1, 1, 3, 500);
        var q = Purchase(2, 2, 5, 200);
        var extra = Purchase(3, 3, 1, 1000);
        var whole = PrepareSelected([p, q, extra]).Basis!;
        var policy = StagePolicy();
        var authority = StageAuthority(whole, policy);
        var pack = Cash(bps: 0) with { Family = "set_price", PercentageBps = null, SetPriceVariant = "bundle",
            BundleId = Id(17000), BundleRevision = 1, BundleCompositionMode = "fixed_all_of",
            BundlePriceMinor = 700, ReceiptMode = "repeating", Caps = [new(Benefit, "money", 399)] };
        var proof = new CampaignRewardEconomicBundleProof(new(Id(17000), 1), Seller, "IR", "IRR",
            new string('a', 64), true, 10,
            [new(p.OfferId!.Value, p.RewardFacts!.Offer!.VariantId, Seller, 1, p.RewardFacts!.Quantity!, 10),
                new(q.OfferId!.Value, q.RewardFacts!.Offer!.VariantId, Seller, 2, q.RewardFacts!.Quantity!, 20)],
            new Dictionary<Guid, decimal> { [p.OfferId.Value] = 3, [q.OfferId.Value] = 5 });
        var candidate = StageCampaign(11, whole, policy, p.LineId, [pack]);
        candidate = candidate with { Candidate = candidate.Candidate with { MatchedLineIds = [q.LineId, p.LineId] },
            EconomicBundleProofs = new Dictionary<Guid, CampaignRewardEconomicBundleProof> { [Benefit] = proof } };
        var other = StageCampaign(12, whole, policy, extra.LineId, [Cash(bps: 1000)]);
        CampaignSelectedMerchandiseStageResult Run(CampaignSelectedMerchandiseCampaign c,
            bool includeOther = true) => CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority,
                includeOther ? [other, c] : [c], policy, SelectedBudget(), default);
        var result = Run(candidate);
        Assert.Equal(CampaignSelectedMerchandiseStageStatus.Prepared, result.Status);
        var preview = result.Preview!;
        var step = preview.Steps[0];
        Assert.Equal(CampaignSelectedMerchandiseFamily.SetPrice, step.Family);
        Assert.Null(step.SetPrice);
        Assert.Equal(1L, step.EconomicBundle!.Calculation!.SelectedCompleteUnits);
        Assert.Equal(200L, step.DiscountMinor);
        Assert.Equal(700L, step.EconomicBundle.Calculation.SpecialTotalMinor);
        Assert.Equal(3200L, preview.RemainingMinor);
        Assert.Equal(900L, preview.RemainingByLine[extra.LineId]);
        Assert.Equal(1L, step.QuantitySlices.Single(x => x.Key.SubjectId == p.LineId).QuantityScaled);
        Assert.Equal(2L, step.QuantitySlices.Single(x => x.Key.SubjectId == q.LineId).QuantityScaled);
        Assert.All(step.QuantitySlices, x => Assert.Equal(CampaignCompositionResourceKind.PaidLine, x.Key.Kind));
        Assert.Equal(step.DiscountMinor, step.Lines.Sum(x => x.DiscountMinor));

        Assert.Null(Run(candidate with { EconomicBundleProofs = null }).Preview);
        foreach (var invalid in new[] { proof with { Complete = false }, proof with { Key = new(Id(17000), 2) },
            proof with { Market = "ZZ" }, proof with { FullPaidOfferDemand = null },
            proof with { FullPaidOfferDemand = new Dictionary<Guid, decimal>
                { [p.OfferId.Value] = 2, [q.OfferId.Value] = 5 } } })
            Assert.Null(Run(candidate with { EconomicBundleProofs =
                new Dictionary<Guid, CampaignRewardEconomicBundleProof> { [Benefit] = invalid } }).Preview);
        var zero = candidate with { Terms = candidate.Terms with { Document = candidate.Terms.Document with
            { Benefits = [pack with { Caps = [new(Benefit, "money", 199)] }] } } };
        var zeroStep = Assert.Single(Run(zero, false).Preview!.Steps);
        Assert.Equal(0L, zeroStep.DiscountMinor);
        Assert.Empty(zeroStep.QuantitySlices);

        var overlapping = StageCampaign(13, whole, policy, p.LineId, [Cash(bps: 1000)]);
        var blocked = CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority, [candidate, overlapping],
            policy, SelectedBudget(), default);
        Assert.Equal(CampaignSelectedMerchandiseStageReason.ResidualQuantityUnproved, blocked.Reason);
        Assert.Null(blocked.Preview);
        var (unit, matrix) = UnitPrice(p, 400);
        var unitCampaign = StageCampaign(14, whole, policy, p.LineId, [unit], matrix);
        Assert.Equal(CampaignSelectedMerchandiseStageReason.SameFamilyOrderUnproved,
            CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority, [unitCampaign, candidate],
                policy, SelectedBudget(), default).Reason);
    }

    [Fact]
    public void Final_price_proof_projection_binds_snapshot_and_freezes_owner_collections_without_inventing_missing_proof()
    {
        var p = Purchase(1, 1, 1, 500);
        var whole = PrepareSelected([p]).Basis!;
        var policy = StagePolicy();
        var (benefit, _) = UnitPrice(p, 400);
        var pack = Cash(bps: 0) with { Family = "set_price", PercentageBps = null, SetPriceVariant = "bundle",
            BundleId = Id(17000), BundleRevision = 1, BundleCompositionMode = "fixed_all_of",
            BundlePriceMinor = 400 };
        var campaign = StageCampaign(15, whole, policy, p.LineId, [benefit, pack]);
        var id = campaign.Candidate.Id;
        var fingerprint = campaign.Terms.TermsFingerprint;
        var hash = new string('b', 64);
        var header = new CampaignCompositionRevisionHeader(id.RevisionId, id.CampaignId, 4, fingerprint,
            "IRR", Seller, "IR", true, false, At, null, At, At, At, null);
        var seed = new CampaignCompositionCandidateSeed(id, header, hash, [benefit.BenefitId, pack.BenefitId], [p.LineId],
            [Seller], [], [], [], []);
        var d = new CampaignCartEligibilityDecision("IRR", id.CampaignId, id.RevisionId, 4,
            campaign.Terms.PromotionId, campaign.Terms.PromotionVersionId, campaign.Terms.RuleVersion,
            fingerprint, true, "TEST", [p.LineId], [CampaignCartEligibilityReader.MapPurchase(p)], [], []);
        var candidate = new CampaignRewardCandidatePreparation(d, "TEST", campaign.Terms, hash);
        var input = new CampaignCompositionBatchProjection(whole.CartId, whole.CartVersion, whole.EvaluatedAt,
            whole.Scope, [new("IRR", 0, [], [], [seed], [], null)]);
        var offers = new List<ScopedPriceOfferIdentity> { new(p.OfferId!.Value, Seller) };
        var matrix = new Dictionary<Guid, CampaignRewardSetPriceMatrixProof>
            { [benefit.BenefitId] = new("IR", "IRR", true, offers, []) };
        var unit = new Dictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof>>
            { [id.RevisionId] = matrix };
        var components = new List<CampaignRewardEconomicBundleComponent>
        {
            new(p.OfferId.Value, p.RewardFacts!.Offer!.VariantId, Seller, 1, p.RewardFacts.Quantity!, 10)
        };
        var demand = new Dictionary<Guid, decimal> { [p.OfferId.Value] = 1 };
        var bundleMap = new Dictionary<Guid, CampaignRewardEconomicBundleProof>
        {
            [pack.BenefitId] = new(new(Id(17000), 1), Seller, "IR", "IRR", fingerprint, true, 10, components, demand)
        };
        var bundles = new Dictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof>>
            { [id.RevisionId] = bundleMap };
        CampaignCompositionBatchProjection? Attach(CampaignRewardCandidatePreparation c) =>
            CampaignCompositionPriceProofProjection.Attach(input, [c], "IR", unit, bundles, SelectedBudget(), default);
        var retained = Attach(candidate)!.Partitions.Single().Candidates.Single().PriceProofs!;
        Assert.Equal(id, retained.Id);
        Assert.Equal(4L, retained.SourceRevisionNumber); // not a CommercialRevision
        Assert.Equal(hash, retained.PayloadHash);
        offers.Clear();
        matrix.Clear();
        components.Clear();
        demand.Clear();
        bundleMap.Clear();
        Assert.Single(retained.Unit[benefit.BenefitId].Offers);
        Assert.Single(retained.EconomicBundle[pack.BenefitId].Components);
        Assert.Equal(1m, retained.EconomicBundle[pack.BenefitId].FullPaidOfferDemand![p.OfferId.Value]);
        var absent = Attach(candidate)!.Partitions.Single().Candidates.Single().PriceProofs!;
        Assert.Empty(absent.Unit);
        Assert.Empty(absent.EconomicBundle);
        Assert.Null(Attach(candidate with { PayloadHash = new string('c', 64) }));
        bundles[id.RevisionId] = new Dictionary<Guid, CampaignRewardEconomicBundleProof>
        {
            [benefit.BenefitId] = new(new(Id(99), 1), Seller, "IR", "IRR", fingerprint, true, 1, [], null)
        };
        Assert.Null(Attach(candidate)); // wrong family, even though the BenefitId is real
    }

    [Fact]
    public void Approved_residual_cash_uses_only_unconsumed_units_and_carries_prior_payable()
    {
        var p = Purchase(1, 1, 2, 500);
        var whole = PrepareSelected([p]).Basis!;
        var old = StagePolicy();
        var policy = StagePolicy(residual: true);
        Assert.NotEqual(old.Fingerprint, policy.Fingerprint);
        Assert.NotEqual(policy.Fingerprint, StagePolicy(residual: true, tier: true).Fingerprint);
        var authority = StageAuthority(whole, policy);
        var (unit, proof) = UnitPrice(p, 400, 100);
        var set = StageCampaign(1, whole, policy, p.LineId, [unit], proof);
        var percent = StageCampaign(2, whole, policy, p.LineId, [Cash(bps: 1000)]);
        var result = CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority,
            [percent, set], policy, SelectedBudget(), default);
        Assert.Equal(CampaignSelectedMerchandiseStageStatus.Prepared, result.Status);
        var preview = result.Preview!;
        Assert.Equal(850L, preview.RemainingMinor); // 400 already repriced + 450 unconsumed
        var step = preview.Steps[1];
        Assert.Equal(50L, step.DiscountMinor);
        Assert.Equal(500L, step.Cash!.Calculation!.PreBenefitMinor);
        var row = Assert.Single(step.Lines);
        Assert.Equal(1000L, row.OriginalBaseMinor);
        Assert.Equal(900L, row.PreBenefitMinor);
        Assert.Equal(2L, row.MatchedQuantityScaled);
        Assert.Equal(1L, row.ConsumedQuantityScaled);
        Assert.Equal(1L, Assert.Single(step.QuantitySlices).OffsetScaled);
        Assert.Equal(1L, Assert.Single(step.QuantitySlices).QuantityScaled);
        var mismatch = CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority with
            { CurrentApprovedPolicy = old.Identity }, [percent, set], policy, SelectedBudget(), default);
        Assert.Equal(CampaignSelectedMerchandiseStageReason.MissingOrStalePolicy, mismatch.Reason);
    }

    [Fact]
    public void Residual_requires_exact_allocated_money_split_and_cannot_reuse_exhausted_scope()
    {
        var p = Purchase(1, 1, 1m, 3, precision: 1, step: 0.5m);
        var whole = PrepareSelected([p]).Basis!;
        var policy = StagePolicy(residual: true);
        var authority = StageAuthority(whole, policy);
        var (unit, proof) = UnitPrice(p, 1, 1);
        var set = StageCampaign(1, whole, policy, p.LineId, [unit], proof);
        var percent = StageCampaign(2, whole, policy, p.LineId, [Cash(bps: 5000)]);
        var first = CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority,
            [set], policy, SelectedBudget(), default);
        Assert.Equal(CampaignSelectedMerchandiseStageStatus.Prepared, first.Status);
        Assert.Equal(5L, Assert.Single(first.Preview!.Steps[0].QuantitySlices).QuantityScaled);
        var result = CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority,
            [set, percent], policy, SelectedBudget(), default);
        Assert.Equal(CampaignSelectedMerchandiseStageReason.ResidualQuantityUnproved, result.Reason);
        Assert.Null(result.Preview); // 1.5 minor residual cannot be assigned without a split policy
        var fixedAmount = StageCampaign(3, whole, policy, p.LineId, [Cash("total", 1)]);
        var exhausted = CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority,
            [percent, fixedAmount], policy, SelectedBudget(), default);
        Assert.Equal(CampaignSelectedMerchandiseStageReason.ResidualQuantityUnproved, exhausted.Reason);
    }

    [Fact]
    public void Approved_tier_consumes_actual_residual_scope_and_uses_its_threshold()
    {
        var p = Purchase(1, 1, 2, 500);
        var whole = PrepareSelected([p]).Basis!;
        var policy = StagePolicy(residual: true, tier: true);
        var authority = StageAuthority(whole, policy);
        var (unit, proof) = UnitPrice(p, 400, 100);
        var set = StageCampaign(1, whole, policy, p.LineId, [unit], proof);
        BenefitInput Tier(long min) => Cash(bps: 0) with { Family = null, Form = CampaignContractRules.Tiered,
            TierBasis = "spend", TierMode = "final", ReceiptMode = null, PercentageBps = null,
            Tiers = [new(Id(16000), "spend", null, null, min, 2000,
                [new(Id(16001), "percentage", 1000, null)], [], [])] };
        CampaignSelectedMerchandisePreview Run(BenefitInput t)
        {
            var candidate = StageCampaign(2, whole, policy, p.LineId, [t]);
            return CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority,
                [candidate, set], policy, SelectedBudget(), default).Preview!;
        }
        var reached = Run(Tier(1));
        Assert.Equal(850L, reached.RemainingMinor);
        var step = reached.Steps[1];
        Assert.Equal(500L, step.Tier!.Calculation!.Tier.ValueScaled);
        Assert.Equal(50L, step.DiscountMinor);
        Assert.Equal(1L, Assert.Single(step.QuantitySlices).OffsetScaled);
        var notReached = Run(Tier(600));
        Assert.Equal(900L, notReached.RemainingMinor);
        Assert.Empty(notReached.Steps[1].QuantitySlices);
    }

    [Fact]
    public void Actual_merchandise_slices_must_cover_own_invariant_and_never_consume_another_candidates_invariant()
    {
        var p = Purchase(1, 1, 2, 500);
        var whole = PrepareSelected([p]).Basis!;
        var policy = StagePolicy(residual: true);
        var authority = StageAuthority(whole, policy);
        var key = Assert.Single(authority.Resources).Key;
        var (unit, proof) = UnitPrice(p, 400, 100);
        var set = StageCampaign(1, whole, policy, p.LineId, [unit], proof);
        var percent = StageCampaign(2, whole, policy, p.LineId, [Cash(bps: 1000)]);
        CampaignSelectedMerchandiseCampaign Claim(CampaignSelectedMerchandiseCampaign c, long offset) =>
            c with { Candidate = c.Candidate with { InvariantClaims = [new(key, 0, offset, 1)] } };
        CampaignSelectedMerchandiseStageResult Run(params CampaignSelectedMerchandiseCampaign[] candidates) =>
            CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority, candidates, policy, SelectedBudget(), default);
        Assert.Equal(CampaignSelectedMerchandiseStageReason.InvariantClaimsUnproved, Run(Claim(set, 1)).Reason);
        Assert.Equal(CampaignSelectedMerchandiseStageReason.InvariantClaimsUnproved, Run(set, Claim(percent, 0)).Reason);
        Assert.Equal(CampaignSelectedMerchandiseStageStatus.Prepared, Run(Claim(set, 0), Claim(percent, 1)).Status);
    }

    [Fact]
    public void Quantity_cumulative_tier_still_needs_approved_marginal_allocation()
    {
        var p = Purchase(1, 1, 2, 500);
        var whole = PrepareSelected([p]).Basis!;
        var policy = StagePolicy(tier: true);
        var authority = StageAuthority(whole, policy);
        var tier = Cash(bps: 0) with { Family = null, Form = CampaignContractRules.Tiered,
            TierBasis = "quantity", TierMode = "cumulative", QuantityPrecision = 0,
            ReceiptMode = null, PercentageBps = null,
            Tiers = [new(Id(16000), "quantity", 1, 2, null, null,
                [new(Id(16001), "percentage", 1000, null)], [], [])] };
        var candidate = StageCampaign(1, whole, policy, p.LineId, [tier]);
        var result = CampaignSelectedPlanCalculator.CalculateMerchandise(whole, authority,
            [candidate], policy, SelectedBudget(), default);
        Assert.Equal(CampaignSelectedMerchandiseStageReason.QuantityUnproved, result.Reason);
        Assert.Null(result.Preview);
    }
    [Fact]
    public void V06_setprice_1000_to_800_then_ten_percent_is_720_arithmetic_but_shared_quantity_is_not_admitted()
    {
        var paid = Purchase(1, 1, 1, 1000);
        var basis = PrepareSelected([paid]).Basis!;
        var (unit, proof) = UnitPrice(paid, 800);
        foreach (var policy in new[] { StagePolicy(), StagePolicy(residual: true) })
        {
            var authority = StageAuthority(basis, policy);
            var set = StageCampaign(1, basis, policy, paid.LineId, [unit], proof);
            var percent = StageCampaign(2, basis, policy, paid.LineId, [Cash(bps: 1000)]);
            var first = CampaignSelectedPlanCalculator.CalculateMerchandise(basis, authority, [set], policy, SelectedBudget(), default);
            Assert.Equal(800L, first.Preview!.RemainingMinor);
            Assert.True(CampaignSelectedMerchandiseCalculator.TryRecalculateCash(basis, percent.Candidate,
                Cash(bps: 1000), first.Preview.RemainingByLine, SelectedBudget(), default, out var arithmetic));
            Assert.Equal(80L, arithmetic!.Proposal.Calculation!.DiscountMinor);
            Assert.Equal(720L, arithmetic.TotalRemainingMinor);
            // The existing approved rule models exclusive native consumption, not same-unit stacking.
            // Do not turn the arithmetic example into economic authority or a fabricated 720 winner.
            var selected = CampaignSelectedPlanCalculator.CalculateMerchandise(basis, authority,
                [percent, set], policy, SelectedBudget(), default);
            Assert.Equal(CampaignSelectedMerchandiseStageReason.ResidualQuantityUnproved, selected.Reason);
            Assert.Null(selected.Preview);
        }
    }

    [Fact]
    public void Indexed_ledger_preserves_original_rounded_group_allocations_and_never_reuses_mutated_alternatives()
    {
        var p = Purchase(1, 1, 0.5m, 3, precision: 1, step: 0.1m);
        var q = Purchase(2, 1, 0.5m, 3, precision: 1, step: 0.1m);
        var other = Purchase(3, 3, 1, 100);
        var basis = PrepareSelected([p, q, other]).Basis!;
        var policy = StagePolicy();
        var source = StageCampaign(1, basis, policy, p.LineId, [Cash(bps: 10000)]);
        var c = source.Candidate;
        var work = SelectedBudget();
        var index = CampaignSelectedMoneyIndex.Create(basis, [c], work, default)!;
        var ledger = index.NewLedger(); var fresh = index.NewLedger();
        var original = CampaignSelectedMerchandiseCalculator.InitialRemaining(basis, work, default);
        Assert.True(CampaignSelectedMerchandiseCalculator.TryProject(basis, c, original, work, default, out var oldScope));
        Assert.True(ledger.TryProject(c, work, default, out var scope));
        Assert.Equal(oldScope!.Original.TotalMinor, scope!.Original.TotalMinor);
        Assert.Equal(oldScope.Original.Groups.SelectMany(g => g.Lines), scope.Original.Groups.SelectMany(g => g.Lines));
        Assert.Equal(oldScope.RemainingByLine.ToArray(), scope.RemainingByLine.ToArray());
        Assert.True(CampaignSelectedMerchandiseCalculator.TryRecalculateCash(basis, c, Cash(bps: 10000), original, work, default, out var cash));
        var calc = cash!.Proposal.Calculation!;
        Assert.True(ledger.TryApply(scope, calc.Lines, calc.DiscountMinor, calc.PostBenefitMinor, work, default));
        Assert.False(ledger.TryApply(scope, calc.Lines, calc.DiscountMinor, calc.PostBenefitMinor, work, default));
        Assert.False(ledger.TryProject(c with { MatchedLineIds = [q.LineId] }, work, default, out _));
        var snapshot = ledger.Freeze();
        Assert.Equal(cash.TotalRemainingMinor, ledger.RemainingMinor);
        Assert.Equal(cash.RemainingByLine.OrderBy(x => x.Key).ToArray(), snapshot.OrderBy(x => x.Key).ToArray());
        Assert.True(fresh.TryProject(c, work, default, out var initialAgain));
        Assert.Equal(scope.TotalRemainingMinor, initialAgain!.TotalRemainingMinor);
        Assert.False(ledger.TryApply(scope, calc.Lines, calc.DiscountMinor, calc.PostBenefitMinor, work, default));
        Assert.Equal(original[other.LineId], snapshot[other.LineId]);
        Assert.Equal(cash.TotalRemainingMinor, snapshot.Values.Sum());
    }

}
