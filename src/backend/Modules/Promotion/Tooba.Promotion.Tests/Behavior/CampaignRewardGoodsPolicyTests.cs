using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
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
}
