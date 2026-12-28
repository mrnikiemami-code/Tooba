using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignRewardCostPolicyTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly string Fingerprint = new('a', 64);
    private static readonly DateTimeOffset At = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid SellerA = Id(701);
    private static readonly Guid SellerB = Id(702);

    private static BenefitInput Cash(int id = 1) =>
        new(BenefitId: Id(id), Form: "single", Family: "percentage_off", TierBasis: null, TierMode: null,
            QuantityPrecision: null, ReceiptMode: "once", RepeatStep: null, RepeatCap: null,
            PercentageBps: 5000, AmountMinor: null, FixedMode: null, SetPriceVariant: null,
            BundleId: null, BundleRevision: null, BundleCompositionMode: null, ChooseNCount: null, BundlePriceMinor: null,
            ChooseCount: null, ShippingDiscountKind: null, ShippingMethodScope: null, ShippingPercentageBps: null,
            ShippingAmountMinor: null, CreditVersion: null, CreditKind: null, CreditPercentageBps: null,
            CreditAmountMinor: null, CreditExpiryKind: null, CreditExpiryDays: null, LoyaltyVersion: null,
            LoyaltyAwardMode: null, LoyaltyFixedPoints: null, LoyaltyIncrementMinor: null, LoyaltyPointsPerIncrement: null,
            GiftItems: [], SetPriceTargets: [], CombinationItems: [], ShippingMethods: [], Tiers: [], Caps: []);

    private static CampaignRewardSnapshotTerms Terms(params BenefitInput[] benefits) =>
        new(1, 1, Id(900), Id(901), null, Fingerprint, Id(902), Id(903), 1, 0,
            new("IRR", null, benefits,
                [new(Id(100), "campaign_default", null, "shared",
                    [new(Id(101), "platform", null, 3000), new(Id(102), "seller", null, 7000)])],
                new("unlimited", null, null, null, null, 90, "automatic", null,
                    [new(Id(110), "seller", null, 500)])), false, []);

    private static CampaignRewardScopeStamp Stamp => new(Id(999), 2, Id(900), Id(901), Fingerprint, "IRR", 0, [Id(10), Id(11)]);

    private static EligibilityPurchase Purchase(int line, Guid seller, long amount) =>
        new EligibilityPurchase(Id(line), Id(200 + line), seller, Id(300 + line), Id(400 + line),
            1, amount, amount, null, PriceId: Id(500 + line))
        {
            RewardFacts = new(Id(line), new(Id(703), 0, null, QuantityRoundingMode.Nearest),
                new(Id(200 + line), Id(300 + line), seller, true, false, null), null,
                new(Id(500 + line), "Base", "v1", At, null, "IRR", null, null, false))
        };

    private static CampaignRewardCandidateFacts Facts()
    {
        Assert.True(CampaignRewardCurrency.TryCreate("IRR", 0, out var currency));
        Assert.True(CampaignRewardPaidBasisCompiler.TryCompile(currency, QuantityRoundingMode.Nearest,
            QuantityRoundingMode.Nearest, At, [Purchase(10, SellerA, 40), Purchase(11, SellerB, 160)],
            out var basis, out var blocker), blocker);
        return new(0, QuantityRoundingMode.Nearest, [], [], PaidMoneyBasis: basis);
    }

    private static CampaignRewardCostSources Empty => new([], [], [], [], [], [], [], [], []);

    private static CampaignCartEligibilityDecision Decision(CampaignRewardSnapshotTerms t) =>
        new("IRR", t.CampaignId, t.RevisionId, 1, t.PromotionId, t.PromotionVersionId, 1,
            t.TermsFingerprint, true, "ELIGIBLE", Stamp.MatchedLineIds,
            [new(Id(10), SellerA, Id(210), Id(310), Id(410), null, null, 1, 40, 40, Id(510), null, null),
                new(Id(11), SellerB, Id(211), Id(311), Id(411), null, null, 1, 160, 160, Id(511), null, null)],
            [], []);

    [Fact]
    public void Candidate_gate_projection_keeps_all_canonical_execution_boundaries_without_stopping_independent_math()
    {
        var cash = Terms(Cash());
        var platform = CampaignRewardExecutionGatePolicy.FromTerms(cash, true);
        Assert.Equal(new[]
        {
            "GATE-BUDGET-FUNDING-RESIDUAL-REFUND",
            "GATE-COMPOSITION-CONFLICT",
            "GATE-PARTICIPATION-LIFECYCLE-EDGES",
            "GATE-REFUND-ALLOCATION",
            "GATE-TAX-ORDERING"
        }, platform);
        Assert.Empty(CampaignContractRules.ActivationBlockers(cash.Document)); // S11 semantics unchanged.
        Assert.DoesNotContain("GATE-PARTICIPATION-LIFECYCLE-EDGES",
            CampaignRewardExecutionGatePolicy.FromTerms(cash, false));
        Assert.DoesNotContain("GATE-PARTICIPATION-LIFECYCLE-EDGES",
            CampaignRewardExecutionGatePolicy.FromTerms(cash with { SellerPartyId = SellerA }, true));

        var facts = Facts() with { ExecutionGates = platform };
        var goods = CampaignRewardGoodsPolicy.CalculateIndependent(cash.Document.Benefits, facts.PaidMoneyBasis,
            Stamp.MatchedLineIds, null);
        Assert.Equal(CampaignRewardGoodsStatus.Calculated, Assert.Single(goods).Status);
        var limits = CampaignRewardLimitPolicy.Prepare(cash, Stamp);
        var sources = Empty with { Goods = goods };
        var costs = CampaignRewardCostPolicy.ProjectIndependent(cash, Stamp, facts, true, limits, sources);
        Assert.Equal(CampaignRewardFundingStatus.Provisional, Assert.Single(costs).Funding.Status);
        var merged = CampaignRewardExecutionGatePolicy.WithVerifiedProposals(facts, sources, limits, costs);
        Assert.Empty(merged.UnresolvedGates);
        Assert.Equal(platform.ToArray(), merged.ExecutionGates!.ToArray());
        Assert.Equal("CASH_PROPOSALS_NOT_ADMITTED", CampaignRewardBatchReader.ProposalStatus(goods, [], [], [], [], [], [], [], []));
    }

    [Fact]
    public void Candidate_gates_report_coupon_partner_legacy_and_family_dependencies_without_guessing_tier_semantics()
    {
        var all = Terms(
            Cash(1) with { Family = "set_price", SetPriceVariant = "bundle", BundleCompositionMode = "choose_n" },
            Cash(2) with { Form = "tiered", Family = null, TierMode = "marginal" },
            Cash(3) with { Family = "gift_choice", GiftItems = [new(Id(20), "offer", Id(21), null, null, 1)] },
            Cash(4) with { Family = "shipping_discount" },
            Cash(5) with { Family = "cashback" },
            Cash(6) with { Family = "loyalty_points" });
        all = all with { HasCoupon = true, Document = all.Document with
        {
            Limits = all.Document.Limits! with { FunderLimits = [new(Id(110), "partner", Id(111), 500)] }
        } };
        var gates = CampaignRewardExecutionGatePolicy.FromTerms(all, true);
        // All 16 frozen S11 IDs plus the pre-existing local gift-choice proof gate.
        Assert.Equal(new[]
        {
            "GATE-BUDGET-FUNDING-RESIDUAL-REFUND", "GATE-BUNDLE-CATALOG-CONTRACT", "GATE-CHOOSE-N",
            "GATE-COMPOSITION-CONFLICT", "GATE-COUPON-CODE-POLICY", "GATE-COUPON-ORDERING-EXCLUSIVITY",
            "GATE-CREDIT-REDEMPTION-RELEASE", "GATE-GIFT-CHOICE-SCOPE", "GATE-GIFT-SUPPLY-VALUATION-CONTRACT",
            "GATE-LOYALTY-PROGRAM-FUNDING", "GATE-MARGINAL-TIER", "GATE-PARTICIPATION-LIFECYCLE-EDGES",
            "GATE-PARTNER-MASTER-REGISTRY", "GATE-REFUND-ALLOCATION",
            "GATE-SETPRICE-UNCONVENTIONAL-THRESHOLD", "GATE-SHIPPING-QUOTE-SCOPE", "GATE-TAX-ORDERING"
        }, gates);
        var cumulative = Terms(Cash() with { Form = "tiered", Family = null, TierMode = "cumulative" });
        Assert.DoesNotContain("GATE-MARGINAL-TIER", CampaignRewardExecutionGatePolicy.FromTerms(cumulative, true));

        // Local proof gates, including a marginal allocation requirement detected by
        // the tier policy, stay visible only when the verified proposal carries them.
        var facts = Facts() with { ExecutionGates = CampaignRewardExecutionGatePolicy.FromTerms(cumulative, true) };
        var sources = Empty with { Tiers = [new(Id(1), CampaignRewardGoodsStatus.Blocked,
            "TIER_QUANTITY_CONTEXT_UNPROVED", null, ["GATE-MARGINAL-TIER", "GATE-TIER-QUANTITY-SCOPE-PROOF"])] };
        var result = CampaignRewardExecutionGatePolicy.WithVerifiedProposals(facts, sources,
            CampaignRewardLimitPolicy.Prepare(cumulative, Stamp), []);
        Assert.Contains("GATE-MARGINAL-TIER", result.ExecutionGates!);
        Assert.Contains("GATE-TIER-QUANTITY-SCOPE-PROOF", result.ExecutionGates!);
        Assert.Empty(result.UnresolvedGates);
    }

    [Fact]
    public void Actual_cash_line_savings_not_gross_are_funded_and_final_scope_is_exact()
    {
        var terms = Terms(Cash()); var facts = Facts();
        var cash = CampaignRewardGoodsPolicy.CalculateIndependent(terms.Document.Benefits, facts.PaidMoneyBasis,
            Stamp.MatchedLineIds, null);
        var limits = CampaignRewardLimitPolicy.Prepare(terms, Stamp);
        var result = CampaignRewardCostPolicy.ProjectIndependent(terms, Stamp, facts, true, limits, Empty with { Goods = cash });
        var cost = Assert.Single(result);
        Assert.Equal(100L, cost.Vector.MerchandiseMinor);
        Assert.Equal(0L, cost.Vector.GiftCostMinor);
        Assert.Equal(0L, cost.Vector.DeferredCreditMinor);
        Assert.Equal(0L, cost.Vector.LoyaltyPoints);
        Assert.Equal(20L, cost.Portions.Single(p => p.SellerPartyId == SellerA).Minor);
        Assert.Equal(80L, cost.Portions.Single(p => p.SellerPartyId == SellerB).Minor);
        Assert.Equal(CampaignRewardFundingStatus.Provisional, cost.Funding.Status);
        Assert.Equal(100L, cost.Funding.Shares.Sum(s => s.Minor));
        // Independent demand remains 100 even if campaign cap is 90; only S14
        // selected-plan cap may issue recalculation ceilings after composition.
        Assert.Equal(90L, limits.Limits!.MaxMonetaryPerOrderMinor);
        var decision = Decision(terms);
        bool Match(CampaignCartEligibilityDecision final, CampaignRewardLimitProposal l, IReadOnlyList<CampaignRewardCostProposal> c)
            => CampaignRewardCostPreviewFence.Matches(Stamp.CartId, Stamp.CartVersion, final, terms, l, c, true, facts, [], []);
        Assert.True(Match(decision, limits, result));
        Assert.False(Match(decision with { RevisionId = Id(999) }, limits, result));
        Assert.False(Match(decision with { LineIds = [Id(10)] }, limits, result));
        Assert.False(Match(decision, limits with { Limits = limits.Limits with { MaxMonetaryPerOrderMinor = 91 } }, result));
        Assert.False(Match(decision, limits, []));
        Assert.False(Match(decision, limits, [cost with { Vector = cost.Vector with { MerchandiseMinor = 101 } }]));
        Assert.False(Match(decision, limits, [cost with { Scope = Stamp with { CurrencyScale = 2 } }]));
        Assert.False(Match(decision, limits, [cost with { Funding = cost.Funding with { Shares = [] } }]));
        // Preserve every seller/dimension total, but alter the authored BPS split.
        var wrongBps = cost.Funding.Shares.Select(s => s.AttributedSellerPartyId == SellerA
            ? s with { Minor = s.Minor + (s.PartyType == "platform" ? 1 : -1) } : s).ToArray();
        Assert.False(Match(decision, limits, [cost with { Funding = cost.Funding with { Shares = wrongBps } }]));
        var fakeProvenance = cost.Funding.Shares.Select(s => s with { FrozenShareId = Id(777) }).ToArray();
        Assert.False(Match(decision, limits, [cost with { Funding = cost.Funding with { Shares = fakeProvenance } }]));
        Assert.False(Match(decision, limits, [cost with { Status = CampaignRewardDeferredStatus.NoAward }]));
        Assert.False(Match(decision, limits, [cost with { Funding = cost.Funding with {
            Status = CampaignRewardFundingStatus.Blocked, Shares = [] } }]));

    }

    [Fact]
    public void Tier_cost_preserves_actual_component_and_line_attribution_after_caps()
    {
        var benefit = Cash() with { Form = "tiered", Family = null, TierBasis = "spend", TierMode = "final",
            ReceiptMode = null, PercentageBps = null, Tiers =
            [new(Id(20), "spend", null, null, 1, 500, [new(Id(21), "percentage", 1000, null),
                new(Id(22), "fixed", null, 10)], [], [new(Id(23), "aggregate", null, null, "money", 25)])] };
        var terms = Terms(benefit); var facts = Facts();
        var tiers = CampaignRewardTierScopedPolicy.CalculateIndependent(terms.Document.Benefits, facts.PaidMoneyBasis,
            Stamp.MatchedLineIds, null);
        var value = Assert.Single(tiers).Calculation!;
        var projected = Assert.Single(CampaignRewardCostPolicy.ProjectIndependent(terms, Stamp, facts, true,
            CampaignRewardLimitPolicy.Prepare(terms, Stamp), Empty with { Tiers = tiers }));
        Assert.Equal(value.Tier.ProposedMoneyMinor, projected.Vector.MerchandiseMinor);
        Assert.Equal(25L, projected.Vector.MerchandiseMinor);
        Assert.All(projected.Portions, p => Assert.Equal(Id(20), p.TierId));
        Assert.Equal(value.ComponentLines.Select(l => (l.TierId, l.ComponentId, l.LineId, l.Minor)).OrderBy(x => x.ComponentId).ThenBy(x => x.LineId),
            projected.Portions.Select(p => (p.TierId!.Value, p.ComponentId!.Value, p.LineId!.Value, p.Minor))
                .OrderBy(x => x.Item2).ThenBy(x => x.Item3));
        Assert.Equal(25L, projected.Funding.Shares.Sum(s => s.Minor));
    }

    [Fact]
    public void Unchosen_gift_missing_shipping_pending_credit_and_points_stay_unknown_without_funding()
    {
        var gift = Cash(2) with { Family = "gift_choice", PercentageBps = null, ChooseCount = 1 };
        var ship = Cash(3) with { Family = "shipping_discount", PercentageBps = null,
            ShippingDiscountKind = "free", ShippingMethodScope = "all_authorized" };
        var credit = Cash(4) with { Family = "cashback", PercentageBps = null, CreditVersion = 2,
            CreditKind = "percentage", CreditPercentageBps = 1000, CreditExpiryKind = "never" };
        var loyalty = Cash(5) with { Family = "loyalty_points", PercentageBps = null,
            LoyaltyVersion = 2, LoyaltyAwardMode = "fixed", LoyaltyFixedPoints = 10 };
        var terms = Terms(gift, ship, credit, loyalty); var facts = Facts();
        var limits = CampaignRewardLimitPolicy.Prepare(terms, Stamp);
        var inputs = Empty with
        {
            Shipping = CampaignRewardShippingPolicy.CalculateIndependent(terms, Stamp, 0, At, null, null),
            Credit = CampaignRewardCreditPolicy.PrepareIndependent(terms, Stamp, 0, facts.PaidMoneyBasis),
            Loyalty = CampaignRewardLoyaltyPolicy.PrepareIndependent(terms, Stamp, 0, facts.PaidMoneyBasis)
        };
        var result = CampaignRewardCostPolicy.ProjectIndependent(terms, Stamp, facts, true, limits, inputs);
        Assert.Null(result.Single(p => p.BenefitId == gift.BenefitId).Vector.GiftCostMinor);
        Assert.Null(result.Single(p => p.BenefitId == ship.BenefitId).Vector.ShippingMinor);
        Assert.Null(result.Single(p => p.BenefitId == credit.BenefitId).Vector.DeferredCreditMinor);
        Assert.Null(result.Single(p => p.BenefitId == loyalty.BenefitId).Vector.LoyaltyPoints);
        Assert.All(result, p => { Assert.Equal(CampaignRewardFundingStatus.Blocked, p.Funding.Status); Assert.Empty(p.Funding.Shares); });
        Assert.True(CampaignRewardCostPreviewFence.Matches(Stamp.CartId, Stamp.CartVersion, Decision(terms), terms, limits, result, true, facts, [], []));
        var forged = result.Select(p => p.BenefitId == loyalty.BenefitId
            ? p with { Vector = p.Vector with { LoyaltyPoints = 0 } } : p).ToArray();
        Assert.False(CampaignRewardCostPreviewFence.Matches(Stamp.CartId, Stamp.CartVersion, Decision(terms), terms, limits, forged, true, facts, [], []));
    }
}
