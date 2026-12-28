using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignRewardLoyaltyPolicyTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly Guid Seller = Id(700);
    private static readonly DateTimeOffset At = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);
    private static readonly string Fingerprint = new('a', 64);
    private static readonly string PlanFingerprint = new('b', 64);

    private static BenefitInput Loyalty(string mode = "per_spend_increment", long? cap = null) =>
        new(BenefitId: Id(800), Form: "single", Family: "loyalty_points", TierBasis: null, TierMode: null,
            QuantityPrecision: null, ReceiptMode: "once", RepeatStep: null, RepeatCap: null,
            PercentageBps: null, AmountMinor: null, FixedMode: null, SetPriceVariant: null,
            BundleId: null, BundleRevision: null, BundleCompositionMode: null, ChooseNCount: null,
            BundlePriceMinor: null, ChooseCount: null, ShippingDiscountKind: null, ShippingMethodScope: null,
            ShippingPercentageBps: null, ShippingAmountMinor: null, CreditVersion: null, CreditKind: null,
            CreditPercentageBps: null, CreditAmountMinor: null, CreditExpiryKind: null, CreditExpiryDays: null,
            LoyaltyVersion: 2, LoyaltyAwardMode: mode, LoyaltyFixedPoints: mode == "fixed" ? 10 : null,
            LoyaltyIncrementMinor: mode == "per_spend_increment" ? 1000000L : null,
            LoyaltyPointsPerIncrement: mode == "per_spend_increment" ? 10 : null,
            GiftItems: [], SetPriceTargets: [], CombinationItems: [], ShippingMethods: [], Tiers: [],
            Caps: cap is long amount ? [new(Id(800), "points", amount)] : []);

    private static CampaignRewardSnapshotTerms Terms(BenefitInput benefit, long? orderCap = null) =>
        new(1, 1, Id(900), Id(901), Seller, Fingerprint, Id(902), Id(903), 1, 0,
            new("IRR", null, [benefit], [], new("unlimited", null, null, null, null, orderCap, "automatic", null, [])),
            false, []);

    private static CampaignRewardScopeStamp Stamp(params int[] lines) =>
        new(Id(999), 2, Id(900), Id(901), Fingerprint, "IRR", 0, lines.Select(Id).ToArray());

    private static EligibilityPurchase Purchase(long gross, int line = 1, Guid? seller = null) =>
        new EligibilityPurchase(Id(line), Id(100 + line), seller ?? Seller, Id(110 + line), Id(120 + line),
            1, gross, gross, null, PriceId: Id(200 + line))
        {
            RewardFacts = new(Id(line), new(Id(703), 0, null, QuantityRoundingMode.Nearest),
                new(Id(100 + line), Id(110 + line), seller ?? Seller, true, false, null), null,
                new(Id(200 + line), "Base", "v1", At, null, "IRR", null, null, false))
        };

    private static CampaignRewardPaidMoneyBasis Paid(params EligibilityPurchase[] lines)
    {
        Assert.True(CampaignRewardCurrency.TryCreate("IRR", 0, out var currency));
        Assert.True(CampaignRewardPaidBasisCompiler.TryCompile(currency, QuantityRoundingMode.Nearest,
            QuantityRoundingMode.Nearest, At, lines, out var result, out var blocker), blocker);
        return result!;
    }

    private static CampaignRewardSelectedNetBasis Selected(long gross = 3000000, long discount = 500000,
        long? allowance = null) => new(Stamp(1), Id(800), Id(904), PlanFingerprint,
            [new(Id(1), Id(201), gross, discount)], allowance);

    private static CampaignRewardLoyaltyProposal Run(BenefitInput benefit, CampaignRewardSelectedNetBasis? selected,
        long gross = 3000000, long? orderCap = null) =>
        CampaignRewardLoyaltyPolicy.Calculate(Terms(benefit, orderCap), benefit, Stamp(1), 0,
            Paid(Purchase(gross)), selected);

    [Theory]
    [InlineData(3000000L, 500000L, 20L, 2L)]
    [InlineData(1000000L, 1L, 0L, 0L)]
    [InlineData(1000000L, 0L, 10L, 1L)]
    [InlineData(2000000L, 2000000L, 0L, 0L)]
    public void Increments_use_final_net_complete_steps_only(long gross, long discount, long points, long increments)
    {
        var result = Run(Loyalty(), Selected(gross, discount), gross);
        Assert.Equal(points > 0 ? CampaignRewardDeferredStatus.Calculated : CampaignRewardDeferredStatus.NoAward, result.Status);
        var value = result.Calculation!;
        Assert.Equal(gross - discount, value.Merchandise.NetMinor);
        Assert.Equal(points, value.AwardPoints);
        Assert.Equal((long?)increments, value.CompletedIncrements);
        Assert.Equal(points > 0 ? CampaignRewardLoyaltyFundingStatus.OwnerValuationUnproved
            : CampaignRewardLoyaltyFundingStatus.NotRequiredForZeroAward, value.FundingStatus);
        Assert.Contains("GATE-LOYALTY-PROGRAM-FUNDING", result.ExecutionGates);
    }

    [Fact]
    public void Fixed_award_once_only_and_points_cap_is_independent_of_cash_cap()
    {
        Assert.Equal(10L, Run(Loyalty("fixed"), Selected()).Calculation!.AwardPoints);
        Assert.Null(Run(Loyalty("fixed"), Selected()).Calculation!.CompletedIncrements);
        Assert.Equal(10L, Run(Loyalty("fixed"), Selected(3000000, 2999999)).Calculation!.AwardPoints);
        Assert.Equal(0L, Run(Loyalty("fixed"), Selected(3000000, 3000000)).Calculation!.AwardPoints);
        Assert.Equal(0L, Run(Loyalty(cap: 0), Selected()).Calculation!.AwardPoints);
        Assert.Equal(15L, Run(Loyalty(cap: 15), Selected()).Calculation!.AwardPoints);
        var b = Loyalty() with { Caps = [new(Id(800), "points", null)] };
        Assert.Equal(20L, Run(b, Selected()).Calculation!.AwardPoints);
        var pointsOnly = Run(Loyalty(), Selected(allowance: 0), orderCap: 0);
        Assert.Equal(CampaignRewardDeferredStatus.Calculated, pointsOnly.Status);
        Assert.Equal(20L, pointsOnly.Calculation!.AwardPoints);
        Assert.Equal(CampaignRewardLoyaltyFundingStatus.OwnerValuationUnproved, pointsOnly.Calculation.FundingStatus);
        Assert.Equal(20L, Run(Loyalty(), Selected(), orderCap: 0).Calculation!.AwardPoints);
    }

    [Fact]
    public void Points_overflow_fails_closed_but_exact_authored_cap_is_applied_before_narrowing()
    {
        long gross = CampaignRewardMath.MaximumMinor;
        var b = Loyalty() with { LoyaltyIncrementMinor = 1, LoyaltyPointsPerIncrement = int.MaxValue };
        var overflow = Run(b, Selected(gross, 0), gross);
        Assert.Equal(CampaignRewardDeferredStatus.Invalid, overflow.Status);
        Assert.Equal("LOYALTY_POINTS_OVERFLOW", overflow.Reason);
        Assert.Null(overflow.Calculation);
        var capped = b with { Caps = [new(Id(800), "points", 25)] };
        Assert.Equal(25L, Run(capped, Selected(gross, 0), gross).Calculation!.AwardPoints);
        Assert.Equal(0L, Run(b with { Caps = [new(Id(800), "points", 0)] },
            Selected(gross, 0), gross).Calculation!.AwardPoints);
        var independent = b with { LoyaltyPointsPerIncrement = 2 };
        Assert.Equal(checked(gross * 2), Run(independent, Selected(gross, 0), gross).Calculation!.AwardPoints);
    }

    [Fact]
    public void No_gross_fallback_and_selected_proof_must_bind_cart_candidate_benefit_and_every_line()
    {
        var b = Loyalty();
        var terms = Terms(b);
        var pending = Run(b, null);
        Assert.Equal(CampaignRewardDeferredStatus.PendingNetBasis, pending.Status);
        Assert.Null(pending.Calculation);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked,
            CampaignRewardLoyaltyPolicy.Calculate(terms, b, Stamp(1), 0, null, null).Status);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked,
            CampaignRewardLoyaltyPolicy.Calculate(terms, b, Stamp(1), 2, Paid(Purchase(3000000)), null).Status);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked,
            CampaignRewardLoyaltyPolicy.Calculate(terms, b, Stamp(1), 0,
                Paid(Purchase(3000000, seller: Id(701))), Selected()).Status);
        var selected = Selected();
        foreach (var bad in new[]
        {
            selected with { Scope = Stamp(1) with { CartVersion = 1 } },
            selected with { Scope = Stamp(1) with { RevisionId = Id(999) } },
            selected with { Scope = Stamp(1) with { TermsFingerprint = PlanFingerprint } },
            selected with { Scope = Stamp(1) with { Currency = "USD" } },
            selected with { Scope = Stamp(2) },
            selected with { BenefitId = Id(801) },
            selected with { SelectedPlanId = Guid.Empty },
            selected with { SelectedPlanFingerprint = "bad" },
            selected with { Lines = [] },
            selected with { Lines = [selected.Lines[0], selected.Lines[0]] },
            selected with { Lines = [selected.Lines[0] with { PriceId = Id(200) }] },
            selected with { Lines = [selected.Lines[0] with { BaseMinor = 3000001 }] },
            Selected(discount: -1), Selected(discount: 3000001)
        })
        {
            var result = Run(b, bad);
            Assert.Equal(CampaignRewardDeferredStatus.Blocked, result.Status);
            Assert.Null(result.Calculation);
        }
    }

    [Fact]
    public void Net_is_aggregated_across_all_proved_lines_once_and_credit_does_not_change_points()
    {
        var b = Loyalty();
        var c = b with { BenefitId = Id(801), Family = "cashback", LoyaltyVersion = null, LoyaltyAwardMode = null,
            LoyaltyIncrementMinor = null, LoyaltyPointsPerIncrement = null, CreditVersion = 2, CreditKind = "percentage",
            CreditPercentageBps = 1000, CreditExpiryKind = "never" };
        var terms = Terms(b);
        terms = terms with { Document = terms.Document with { Benefits = [b, c] } };
        var stamp = Stamp(1, 2);
        var paid = Paid(Purchase(1500000), Purchase(1500000, 2));
        var selected = new CampaignRewardSelectedNetBasis(stamp, b.BenefitId, Id(904), PlanFingerprint,
            [new(Id(2), Id(202), 1500000, 0), new(Id(1), Id(201), 1500000, 500000)], null);
        var points = CampaignRewardLoyaltyPolicy.Calculate(terms, b, stamp, 0, paid, selected);
        var credit = CampaignRewardCreditPolicy.Calculate(terms, c, stamp, 0, paid, selected with { BenefitId = c.BenefitId });
        Assert.Equal(20L, points.Calculation!.AwardPoints);
        Assert.Equal(250000L, credit.Calculation!.DeferredCreditMinor);
        Assert.Equal(2500000L, points.Calculation.Merchandise.NetMinor);
        Assert.Equal(points.Calculation.Merchandise.NetMinor, credit.Calculation.Merchandise.NetMinor);
        Assert.Equal(points.Calculation.Merchandise.Lines.Select(l => l.LineId), credit.Calculation.Merchandise.Lines.Select(l => l.LineId));
        Assert.Equal(CampaignRewardLoyaltyFundingStatus.OwnerValuationUnproved, points.Calculation.FundingStatus);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked, CampaignRewardLoyaltyPolicy.Calculate(terms, b, stamp, 0,
            paid, selected with { Lines = [selected.Lines[0]] }).Status);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked, CampaignRewardLoyaltyPolicy.Calculate(terms, b, stamp, 0,
            paid, selected with { Lines = [selected.Lines[0], selected.Lines[0]] }).Status);
    }

    [Fact]
    public void Legacy_repeat_invalid_increment_and_wrong_cap_unit_never_calculate()
    {
        var b = Loyalty();
        foreach (var bad in new[]
        {
            b with { LoyaltyVersion = 1 },
            b with { ReceiptMode = "repeating", RepeatCap = 2 },
            b with { LoyaltyIncrementMinor = 0 },
            b with { LoyaltyPointsPerIncrement = 0 },
            b with { LoyaltyFixedPoints = 1 },
            Loyalty("fixed") with { LoyaltyFixedPoints = 0 },
            Loyalty("fixed") with { LoyaltyIncrementMinor = 1 },
            b with { Caps = [new(Id(800), "money", 10)] },
            b with { Caps = [new(Id(800), "points", -1)] },
            b with { Caps = [new(Id(801), "points", 10)] },
            b with { Caps = [new(Id(800), "points", 10), new(Id(800), "points", 5)] }
        })
        {
            var result = Run(bad, Selected());
            Assert.Equal(CampaignRewardDeferredStatus.Invalid, result.Status);
            Assert.Null(result.Calculation);
        }
    }

    [Fact]
    public void Preview_fence_and_summary_keep_pending_points_and_reject_unadmitted_awards()
    {
        var b = Loyalty();
        var terms = Terms(b);
        var stamp = Stamp(1);
        var paid = Paid(Purchase(3000000));
        var preview = CampaignRewardLoyaltyPolicy.PrepareIndependent(terms, stamp, 0, paid);
        var p = Assert.Single(preview);
        Assert.Equal(CampaignRewardDeferredStatus.PendingNetBasis, p.Status);
        Assert.Null(p.Calculation);
        var decision = new CampaignCartEligibilityDecision("IRR", terms.CampaignId, terms.RevisionId, 1,
            terms.PromotionId, terms.PromotionVersionId, 1, terms.TermsFingerprint, true, "ELIGIBLE",
            [Id(1)], [], [], []);
        bool Match(CampaignCartEligibilityDecision final, IReadOnlyList<CampaignRewardLoyaltyProposal> points,
            int version = 2) => CampaignRewardDeferredPreviewFence.Matches(Id(999), version, final, terms, [], [], points);

        Assert.True(Match(decision, preview));
        Assert.False(Match(decision, preview, 3));
        Assert.False(Match(decision with { Eligible = false }, preview));
        Assert.False(Match(decision with { LineIds = [Id(2)] }, preview));
        Assert.False(Match(decision with { RevisionId = Id(999) }, preview));
        Assert.False(Match(decision with { TermsFingerprint = PlanFingerprint }, preview));
        Assert.False(Match(decision with { Currency = "USD" }, preview));
        Assert.False(Match(decision, []));
        Assert.False(Match(decision, [p, p]));
        Assert.False(Match(decision, [p with { Scope = stamp with { CurrencyScale = 2 } }]));
        Assert.False(Match(decision, [p with { BenefitId = Id(999) }]));
        Assert.False(Match(decision, [p with { ExecutionGates = [] }]));
        Assert.False(Match(decision, [p with { Status = CampaignRewardDeferredStatus.Calculated }]));
        var selected = CampaignRewardLoyaltyPolicy.Calculate(terms, b, stamp, 0, paid, Selected());
        Assert.Equal(CampaignRewardDeferredStatus.Calculated, selected.Status);
        Assert.False(Match(decision, [selected]));
        Assert.False(Match(decision, [p with { Calculation = selected.Calculation }]));
        Assert.Equal("LOYALTY_PENDING_NET_BASIS",
            CampaignRewardBatchReader.ProposalStatus([], [], [], [], [], [], [], [], preview));
        Assert.Equal("LOYALTY_PROPOSALS_BLOCKED", CampaignRewardBatchReader.ProposalStatus(
            [], [], [], [], [], [], [], [], [p with { Status = CampaignRewardDeferredStatus.Blocked }]));

        var credit = new CampaignRewardCreditProposal(stamp, Id(801), CampaignRewardDeferredStatus.PendingNetBasis,
            "CREDIT_PENDING_NET_BASIS", null, ["GATE-CREDIT-REDEMPTION-RELEASE"]);
        Assert.Equal("CREDIT_PENDING_NET_BASIS",
            CampaignRewardBatchReader.ProposalStatus([], [], [], [], [], [], [], [credit], []));
        Assert.Equal("REWARD_PENDING_NET_BASIS",
            CampaignRewardBatchReader.ProposalStatus([], [], [], [], [], [], [], [credit], preview));
        Assert.Equal("PREPARED_NOT_CALCULATED",
            CampaignRewardBatchReader.ProposalStatus([], [], [], [], [], [], [], [], []));
        var candidate = new CampaignRewardCandidatePreparation(decision, "LOYALTY_PENDING_NET_BASIS",
            terms, "hash", LoyaltyProposals: preview);
        Assert.Single(candidate.LoyaltyProposals!);
    }
}
