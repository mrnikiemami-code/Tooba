using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignRewardTierPolicyTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly Guid Benefit = Id(1);

    private static BenefitInput Terms(string mode, IReadOnlyList<TierInput> tiers,
        string basis = "quantity", short precision = 0, long? cap = null) =>
        new(BenefitId: Benefit, Form: "tiered", Family: null, TierBasis: basis, TierMode: mode,
            QuantityPrecision: basis == "quantity" ? precision : null, ReceiptMode: null, RepeatStep: null,
            RepeatCap: null, PercentageBps: null, AmountMinor: null, FixedMode: null, SetPriceVariant: null,
            BundleId: null, BundleRevision: null, BundleCompositionMode: null, ChooseNCount: null,
            BundlePriceMinor: null, ChooseCount: null, ShippingDiscountKind: null, ShippingMethodScope: null,
            ShippingPercentageBps: null, ShippingAmountMinor: null, CreditVersion: null, CreditKind: null,
            CreditPercentageBps: null, CreditAmountMinor: null, CreditExpiryKind: null, CreditExpiryDays: null,
            LoyaltyVersion: null, LoyaltyAwardMode: null, LoyaltyFixedPoints: null, LoyaltyIncrementMinor: null,
            LoyaltyPointsPerIncrement: null, GiftItems: [], SetPriceTargets: [], CombinationItems: [],
            ShippingMethods: [], Tiers: tiers, Caps: cap is long money ? [new(Benefit, "money", money)] : []);

    private static TierInput Tier(int i, decimal from, decimal to, int bps,
        long? fixedMinor = null, int? gift = null) =>
        new(Id(i), "quantity", from, to, null, null,
            fixedMinor is long fixedAmount ? [new(Id(i + 100), "percentage", bps, null),
                new(Id(i + 200), "fixed", null, fixedAmount)] : [new(Id(i + 100), "percentage", bps, null)],
            gift is int qty ? [new(Id(i + 300), "offer", Id(i + 400), null, null, qty)] : [], []);

    private static CampaignRewardTierCalculation Calculate(BenefitInput benefit, long basis, long? qty)
    {
        Assert.True(CampaignRewardTierPolicy.TryCalculate(benefit, basis, qty, out var result));
        Assert.NotNull(result);
        Assert.True(result!.RequiresComposition);
        Assert.Equal(result.ProposedMoneyMinor, result.ReachedTiers.SelectMany(t => t.Components).Sum(c => c.ActualMinor));
        Assert.InRange(result.ProposedMoneyMinor, 0L, basis);
        return result;
    }

    [Fact]
    public void Required_witness_final_800k_cumulative_850k_and_gifts_once()
    {
        TierInput[] tiers = [Tier(10, 1, 10, 500, 100000, 1),
            Tier(20, 11, 20, 1000, 200000, 2), Tier(30, 21, 30, 2000, 300000, 1)];
        var final = Calculate(Terms("final", tiers), 2500000, 25);
        Assert.Equal(800000L, final.ProposedMoneyMinor);
        Assert.Equal(Id(30), Assert.Single(final.ReachedTiers).TierId);
        Assert.Equal(1m, Assert.Single(final.ReachedTiers[0].GiftIntents).Quantity);
        Assert.False(final.RequiresQuantityAllocationPolicy);
        var cumulative = Calculate(Terms("cumulative", tiers), 2500000, 25);
        Assert.Equal(850000L, cumulative.ProposedMoneyMinor);
        Assert.Equal(new long[] { 10, 10, 5 }, cumulative.ReachedTiers.Select(t => t.CoveredScaled).ToArray());
        Assert.Equal(new long[] { 50000, 100000, 100000 },
            cumulative.ReachedTiers.Select(t => t.Components.Single(c => c.Kind == "percentage").ActualMinor).ToArray());
        Assert.Equal(new decimal[] { 1, 2, 1 },
            cumulative.ReachedTiers.Select(t => Assert.Single(t.GiftIntents).Quantity).ToArray());
        Assert.True(cumulative.RequiresQuantityAllocationPolicy);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10, 100)]
    [InlineData(11, 0)]
    [InlineData(20, 200)]
    [InlineData(21, 0)]
    public void Final_inclusive_bounds_gap_above_last_and_zero(long quantity, long expected)
    {
        TierInput[] tiers = [Tier(10, 1, 10, 1000), Tier(20, 20, 20, 2000)];
        Assert.Equal(expected, Calculate(Terms("final", tiers), 1000, quantity).ProposedMoneyMinor);
        if (quantity > 10)
        {
            var cumulative = Calculate(Terms("cumulative", tiers), 1000, quantity);
            Assert.Equal(quantity >= 20 ? 2 : 1, cumulative.ReachedTiers.Count);
        }
    }

    [Fact]
    public void Fractional_and_spend_coverage_do_not_round_quantity_or_repeat_fixed()
    {
        TierInput[] fractional = [Tier(10, 0.001m, 2.500m, 1000), Tier(20, 2.501m, 3m, 2000, 10)];
        Assert.Equal(Id(10), Assert.Single(Calculate(Terms("final", fractional, precision: 3), 2500, 2500).ReachedTiers).TierId);
        var fraction = Calculate(Terms("cumulative", fractional, precision: 3), 2501, 2501);
        Assert.Equal(new long[] { 2500, 1 }, fraction.ReachedTiers.Select(t => t.CoveredScaled).ToArray());
        Assert.Equal(260L, fraction.ProposedMoneyMinor);
        var spend = Tier(10, 1, 100, 1000, 5) with
        { Basis = "spend", QuantityFrom = null, QuantityTo = null, SpendFromMinor = 1, SpendToMinor = 100 };
        var spend2 = Tier(20, 1, 100, 2000, 10) with
        { Basis = "spend", QuantityFrom = null, QuantityTo = null, SpendFromMinor = 101, SpendToMinor = 200 };
        Assert.Equal(35L, Calculate(Terms("cumulative", [spend, spend2], "spend"), 150, null).ProposedMoneyMinor);
        Assert.Equal(40L, Calculate(Terms("final", [spend, spend2], "spend"), 150, null).ProposedMoneyMinor);
    }

    [Fact]
    public void Caps_preserve_component_provenance_and_conserve_money()
    {
        var tier = Tier(10, 1, 10, 10000, 400, 2) with
        {
            Caps = [new(Id(900), "component", Id(110), null, "money", 600),
                new(Id(901), "aggregate", null, null, "money", 500),
                new(Id(902), "gift_row", null, Id(310), "count", 1)]
        };
        var result = Calculate(Terms("final", [tier], cap: 250), 1000, 5);
        var actual = Assert.Single(result.ReachedTiers);
        var percentage = actual.Components.Single(c => c.Kind == "percentage");
        Assert.Equal(1000L, percentage.RoundedMinor);
        Assert.Equal(600L, percentage.AfterComponentCapMinor);
        Assert.Equal(300L, percentage.AfterTierCapMinor);
        Assert.Equal(150L, percentage.ActualMinor);
        Assert.Equal(100L, actual.Components.Single(c => c.Kind == "fixed").ActualMinor);
        Assert.Equal(1L, Assert.Single(actual.GiftIntents).CountCap!.Value); // intent, not supply
        Assert.Equal(0m, Assert.Single(actual.GiftIntents).ProposedQuantity!.Value); // complete row exceeds count cap
        Assert.Equal(0L, Calculate(Terms("final", [tier], cap: 0), 1000, 5).ProposedMoneyMinor);
        Assert.Equal(100L, Calculate(Terms("final", [Tier(10, 1, 10, 10000, 400)]), 100, 5).ProposedMoneyMinor);
    }

    [Fact]
    public void Invalid_overlap_order_empty_zero_only_duplicate_and_legacy_never_return_partial_math()
    {
        var first = Tier(10, 1, 10, 1000);
        var second = Tier(20, 11, 20, 2000);
        foreach (var invalid in new[]
        {
            Terms("final", [first, second with { QuantityFrom = 10 }]),
            Terms("final", [second, first]),
            Terms("final", [first with { QuantityTo = null }]),
            Terms("final", [Tier(10, 1, 10, 0)]),
            Terms("final", [first, second with { TierId = first.TierId }]),
            Terms("marginal", [first]),
            Terms("cumulative", [first with { Caps = [new(Id(900), "component", Id(999), null, "money", 10)] }])
        })
        {
            Assert.False(CampaignRewardTierPolicy.TryCalculate(invalid, 1000, 5, out var rejected));
            Assert.Null(rejected);
        }
        Assert.False(CampaignRewardTierPolicy.TryCalculate(Terms("final", [first]), 1000, null, out _));
        Assert.False(CampaignRewardTierPolicy.TryCalculate(Terms("final", [first]), 1000, -1, out _));
    }

    private static readonly DateTimeOffset At = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Seller = Id(700);
    private static readonly Guid Unit = Id(701);

    private static EligibilityPurchase Purchase(int line, int product, decimal quantity, decimal price,
        int precision = 0, Guid? unit = null, Guid? seller = null)
    {
        var offerId = Id(1000 + product);
        var priceId = Id(2000 + product);
        var variantId = Id(3000 + product);
        var owner = seller ?? Seller;
        return new EligibilityPurchase(Id(line), offerId, owner, variantId, Id(4000 + product),
            quantity, price, price * quantity, null, PriceId: priceId)
        {
            RewardFacts = new(Id(line), new(unit ?? Unit, precision, null, QuantityRoundingMode.Nearest),
                new(offerId, variantId, owner, true, false, null), null,
                new(priceId, "Base", "v1", At, null, "IRR", null, null, false))
        };
    }

    private static CampaignRewardPaidMoneyBasis Paid(params EligibilityPurchase[] lines)
    {
        Assert.True(CampaignRewardCurrency.TryCreate("IRR", 0, out var currency));
        Assert.True(CampaignRewardPaidBasisCompiler.TryCompile(currency, QuantityRoundingMode.Nearest,
            QuantityRoundingMode.Nearest, At, lines, out var result, out var blocker), blocker);
        return result!;
    }

    private static CampaignRewardTierProposal Scoped(BenefitInput benefit, CampaignRewardPaidMoneyBasis paid,
        Guid[]? matched = null, Guid? seller = null) =>
        Assert.Single(CampaignRewardTierScopedPolicy.CalculateIndependent([benefit], paid,
            matched ?? paid.Groups.SelectMany(g => g.Lines).Select(l => l.LineId).ToArray(), seller ?? Seller));

    [Fact]
    public void Scoped_math_conserves_component_and_line_amounts_and_does_not_imply_admission()
    {
        TierInput[] tiers = [Tier(10, 1, 10, 500, 100000, 1),
            Tier(20, 11, 20, 1000, 200000, 2), Tier(30, 21, 30, 2000, 300000, 1)];
        var benefit = Terms("cumulative", tiers);
        var paid = Paid(Purchase(50, 1, 8, 100000), Purchase(51, 1, 7, 100000), Purchase(52, 2, 10, 100000));
        var proposal = Scoped(benefit, paid);
        Assert.Equal(CampaignRewardGoodsStatus.Calculated, proposal.Status);
        Assert.True(proposal.RequiresComposition);
        Assert.Contains("GATE-TIER-QUANTITY-SCOPE-PROOF", proposal.ExecutionGates);
        Assert.Contains("GATE-MARGINAL-TIER", proposal.ExecutionGates);
        Assert.Contains("GATE-GIFT-SUPPLY-VALUATION-CONTRACT", proposal.ExecutionGates);
        var result = Assert.IsType<CampaignRewardTierScopedCalculation>(proposal.Calculation);
        Assert.Equal(850000L, result.Tier.ProposedMoneyMinor);
        Assert.Equal(1650000L, result.PostBenefitMinor);
        Assert.Equal(result.Tier.ProposedMoneyMinor, result.Lines.Sum(l => l.DiscountMinor));
        Assert.Equal(result.Tier.ProposedMoneyMinor, result.ComponentLines.Sum(l => l.Minor));
        Assert.All(result.Lines, l =>
        {
            Assert.Equal(l.DiscountMinor, result.ComponentLines.Where(s => s.LineId == l.LineId).Sum(s => s.Minor));
            Assert.Equal(l.BasisMinor - l.DiscountMinor, l.PostBenefitMinor);
            Assert.InRange(l.DiscountMinor, 0L, l.BasisMinor);
        });
        foreach (var tier in result.Tier.ReachedTiers)
            Assert.All(tier.Components, c => Assert.Equal(c.ActualMinor, result.ComponentLines
                .Where(s => s.TierId == tier.TierId && s.ComponentId == c.ComponentId).Sum(s => s.Minor)));
        var reversed = Scoped(benefit, Paid(Purchase(52, 2, 10, 100000),
            Purchase(51, 1, 7, 100000), Purchase(50, 1, 8, 100000))).Calculation!;
        Assert.Equal(result.Lines.ToArray(), reversed.Lines.ToArray());
        Assert.Equal(result.ComponentLines.ToArray(), reversed.ComponentLines.ToArray());
        var merged = Scoped(benefit, Paid(Purchase(53, 1, 15, 100000),
            Purchase(52, 2, 10, 100000))).Calculation!;
        Assert.Equal(result.Tier.ProposedMoneyMinor, merged.Tier.ProposedMoneyMinor);
        Assert.Equal(result.Lines.Where(l => l.ProductId == Id(4001)).Sum(l => l.DiscountMinor),
            merged.Lines.Where(l => l.ProductId == Id(4001)).Sum(l => l.DiscountMinor));
    }

    [Fact]
    public void Quantity_context_mismatch_cannot_reward_but_spend_has_no_uom_dependency()
    {
        var benefit = Terms("final", [Tier(10, 1, 10, 1000)]);
        var paid = Paid(Purchase(50, 1, 1, 100), Purchase(51, 2, 1, 100, unit: Id(702)));
        // Campaign matches must cover the exact already-approved paid money facts.
        var missing = Scoped(benefit, paid, [Id(50)]);
        Assert.Equal("TIER_PAID_SCOPE_UNPROVED", missing.Reason);
        Assert.Null(missing.Calculation);
        Assert.Null(Scoped(benefit, paid, seller: Id(999)).Calculation);
        var mixed = Scoped(benefit, paid);
        Assert.Equal(CampaignRewardGoodsStatus.Blocked, mixed.Status);
        Assert.Equal("TIER_QUANTITY_CONTEXT_UNPROVED", mixed.Reason);
        Assert.Null(mixed.Calculation);
        var precisionMismatch = Scoped(benefit, Paid(Purchase(50, 1, 1.5m, 100, precision: 1)));
        Assert.Null(precisionMismatch.Calculation);
        var fractional = Scoped(Terms("final", [Tier(10, 0.01m, 0.25m, 1000)], precision: 2),
            Paid(Purchase(50, 1, 0.25m, 10000, precision: 2)));
        Assert.Equal(250L, fractional.Calculation!.Tier.ProposedMoneyMinor);
        Assert.Equal(25L, fractional.Calculation.Tier.ValueScaled);
        var spend = Tier(10, 1, 10, 1000) with
        { Basis = "spend", QuantityFrom = null, QuantityTo = null, SpendFromMinor = 1, SpendToMinor = 500 };
        var spendResult = Scoped(Terms("final", [spend], "spend"), paid);
        Assert.Equal(20L, spendResult.Calculation!.Tier.ProposedMoneyMinor);
        Assert.DoesNotContain("GATE-TIER-QUANTITY-SCOPE-PROOF", spendResult.ExecutionGates);
        Assert.DoesNotContain("GATE-MARGINAL-TIER", spendResult.ExecutionGates);
    }

    [Fact]
    public void Gift_count_caps_do_not_convert_fractional_uom_or_split_whole_gifts()
    {
        var tier = Tier(10, 1, 10, 1000, gift: 2);
        var gift = tier.Gifts[0] with { Quantity = 0.5m };
        var cap = new TierCapInput(Id(900), "gift_row", null, gift.RowId, "count", 1);
        var fractional = tier with { Gifts = [gift], Caps = [cap] };
        var paid = Paid(Purchase(50, 1, 1, 100));
        var blocked = Scoped(Terms("final", [fractional]), paid);
        Assert.Equal(CampaignRewardGoodsStatus.Blocked, blocked.Status);
        Assert.Equal("TIER_GIFT_COUNT_UNIT_UNPROVED", blocked.Reason);
        Assert.Null(blocked.Calculation);
        var zero = Scoped(Terms("final", [fractional with { Caps = [cap with { CapAmount = 0 }] }]), paid);
        Assert.Equal(0m, Assert.Single(Assert.Single(zero.Calculation!.Tier.ReachedTiers).GiftIntents)
            .ProposedQuantity!.Value);
        Assert.DoesNotContain("GATE-GIFT-SUPPLY-VALUATION-CONTRACT", zero.ExecutionGates);
        var whole = Scoped(Terms("final", [tier with { Caps = [cap] }]), paid);
        Assert.Equal(0m, Assert.Single(Assert.Single(whole.Calculation!.Tier.ReachedTiers).GiftIntents)
            .ProposedQuantity!.Value);
    }

    [Fact]
    public void Final_proposal_invariant_rejects_changed_paid_ids_duplicate_currency_or_scale()
    {
        var benefit = Terms("final", [Tier(10, 1, 10, 1000)]);
        var proposal = Scoped(benefit, Paid(Purchase(50, 1, 1, 100), Purchase(51, 2, 1, 300)));
        var decision = new CampaignCartEligibilityDecision("IRR", Id(800), Id(801), 1, Id(802), Id(803),
            1, "fingerprint", true, "ELIGIBLE", [Id(50), Id(51)], [], [], []);
        Assert.True(CampaignRewardBatchReader.ProposalsMatch(decision, 0, [], [proposal]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision with { LineIds = [Id(50), Id(52)] },
            0, [], [proposal]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision with { LineIds = [Id(50), Id(50)] },
            0, [], [proposal]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision with { Currency = "USD" },
            0, [], [proposal]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision, 2, [], [proposal]));
    }
}
