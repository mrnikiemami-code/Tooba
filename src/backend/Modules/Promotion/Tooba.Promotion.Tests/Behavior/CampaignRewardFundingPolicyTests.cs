using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignRewardFundingPolicyTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly Guid SellerA = Id(701);
    private static readonly Guid SellerB = Id(702);
    private static readonly DateTimeOffset At = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);

    private static BenefitInput Benefit(string family = "percentage_off") =>
        new(BenefitId: Id(1), Form: "single", Family: family, TierBasis: null, TierMode: null,
            QuantityPrecision: null, ReceiptMode: "once", RepeatStep: null, RepeatCap: null,
            PercentageBps: family == "percentage_off" ? 5000 : null, AmountMinor: null, FixedMode: null,
            SetPriceVariant: null, BundleId: null, BundleRevision: null, BundleCompositionMode: null,
            ChooseNCount: null, BundlePriceMinor: null, ChooseCount: null, ShippingDiscountKind: null,
            ShippingMethodScope: null, ShippingPercentageBps: null, ShippingAmountMinor: null, CreditVersion: null,
            CreditKind: null, CreditPercentageBps: null, CreditAmountMinor: null, CreditExpiryKind: null,
            CreditExpiryDays: null, LoyaltyVersion: null, LoyaltyAwardMode: null, LoyaltyFixedPoints: null,
            LoyaltyIncrementMinor: null, LoyaltyPointsPerIncrement: null,
            GiftItems: [], SetPriceTargets: [], CombinationItems: [], ShippingMethods: [], Tiers: [], Caps: []);

    private static FundingPlanInput Shared => new(Id(100), "campaign_default", null, "shared",
        [new(Id(101), "platform", null, 3000), new(Id(102), "seller", null, 7000)]);
    private static FundingPlanInput Platform => new(Id(110), "campaign_default", null, "platform",
        [new(Id(111), "platform", null, null)]);
    private static CampaignRewardSnapshotTerms Terms(BenefitInput benefit, IReadOnlyList<FundingPlanInput> plans,
        IReadOnlyList<FunderLimitInput>? caps = null, Guid? owner = null) =>
        new(1, 1, Id(900), Id(901), owner, new string('a', 64), Id(902), Id(903), 1, 0,
            new("IRR", null, [benefit], plans, new("unlimited", null, null, null, null, null, "automatic", null, caps ?? [])),
            false, []);

    private static CampaignRewardCandidateFacts Facts => new(0, null, [], []);
    private static CampaignRewardCostPortion Goods(Guid seller, int line, long amount) =>
        new(CampaignRewardCostDimension.Merchandise, amount, seller, Id(line), Id(200 + line));

    [Fact]
    public void Reconcile_total_bps_and_actual_seller_savings_once_with_individual_caps()
    {
        var b = Benefit();
        var terms = Terms(b, [Shared], [new(Id(50), "seller", null, 50), new(Id(51), "seller", SellerB, 0)]);
        var vector = new CampaignRewardCostVector(100, 0, 0, 0, 0);
        var portions = new[] { Goods(SellerA, 10, 20), Goods(SellerB, 11, 80) };
        var funding = CampaignRewardFundingPolicy.Calculate(terms, b, Facts, true, vector, portions);
        Assert.Equal(CampaignRewardFundingStatus.Provisional, funding.Status);
        Assert.Equal(100L, funding.Shares.Sum(s => s.Minor));
        Assert.Equal(30L, funding.Shares.Where(s => s.PartyType == "platform").Sum(s => s.Minor));
        var seller = funding.Shares.Where(s => s.PartyType == "seller").ToArray();
        Assert.Equal(70L, seller.Sum(s => s.Minor));
        Assert.All(seller, s => Assert.Equal(s.AttributedSellerPartyId, s.ProviderPartyId));
        Assert.Equal(14L, seller.Single(s => s.ProviderPartyId == SellerA).Minor);
        Assert.Equal(56L, seller.Single(s => s.ProviderPartyId == SellerB).Minor);
        Assert.Equal(50L, seller.Single(s => s.ProviderPartyId == SellerA).Limit.CapMinor);
        Assert.Equal(0L, seller.Single(s => s.ProviderPartyId == SellerB).Limit.CapMinor);
        // These are configured lifetime caps only; no fabricated remaining amount or claim.
        Assert.Equal(20L, funding.Shares.Where(s => s.AttributedSellerPartyId == SellerA).Sum(s => s.Minor));
        Assert.Equal(80L, funding.Shares.Where(s => s.AttributedSellerPartyId == SellerB).Sum(s => s.Minor));
        var reversed = CampaignRewardFundingPolicy.Calculate(terms, b, Facts, true, vector, portions.Reverse().ToArray());
        Assert.Equal(funding.Shares.ToArray(), reversed.Shares.ToArray());
    }

    [Fact]
    public void Stored_allocation_order_controls_remainder_without_duplicate_per_seller_rounding()
    {
        var b = Benefit();
        var plan = Shared with { Allocations = [new(Id(101), "platform", null, 5000), new(Id(102), "seller", null, 5000)] };
        var terms = Terms(b, [plan]);
        var result = CampaignRewardFundingPolicy.Calculate(terms, b, Facts, true, new(2, 0, 0, 0, 0),
            [Goods(SellerA, 10, 1), Goods(SellerB, 11, 1)]);
        Assert.Equal(CampaignRewardFundingStatus.Provisional, result.Status);
        Assert.Equal(1L, result.Shares.Where(s => s.PartyType == "platform").Sum(s => s.Minor));
        Assert.Equal(1L, result.Shares.Where(s => s.PartyType == "seller").Sum(s => s.Minor));
        Assert.Equal(1L, result.Shares.Where(s => s.AttributedSellerPartyId == SellerA).Sum(s => s.Minor));
        Assert.Equal(1L, result.Shares.Where(s => s.AttributedSellerPartyId == SellerB).Sum(s => s.Minor));
    }

    [Fact]
    public void Exact_override_never_falls_back_to_default_and_registry_is_not_partner_admission()
    {
        var b = Benefit();
        var valid = new FundingPlanInput(Id(120), "benefit_override", b.BenefitId, "seller",
            [new(Id(121), "seller", null, 10000)]);
        var amount = new CampaignRewardCostVector(10, 0, 0, 0, 0);
        var portions = new[] { Goods(SellerA, 10, 10) };
        var ok = CampaignRewardFundingPolicy.Calculate(Terms(b, [Platform, valid]), b, Facts, true, amount, portions);
        Assert.Equal(Id(120), ok.PlanId);
        Assert.Equal(SellerA, Assert.Single(ok.Shares).ProviderPartyId);
        var invalid = valid with { Allocations = [new(Id(121), "seller", null, 9000)] };
        var bad = CampaignRewardFundingPolicy.Calculate(Terms(b, [Platform, invalid]), b, Facts, true, amount, portions);
        Assert.Equal(CampaignRewardFundingStatus.Blocked, bad.Status);
        Assert.Equal(Id(120), bad.PlanId);
        Assert.Empty(bad.Shares);
        var partner = valid with { Mode = "partner", Allocations = [new(Id(121), "partner", Id(800), 10000)] };
        var eligible = Facts with { EligiblePartnerIds = [Id(800)] };
        var unadmitted = CampaignRewardFundingPolicy.Calculate(Terms(b, [Platform, partner]), b, eligible, true, amount, portions);
        Assert.Equal(CampaignRewardFundingStatus.Blocked, unadmitted.Status);
        Assert.Equal("FUNDING_PARTNER_ECONOMIC_ADMISSION_UNPROVED", unadmitted.Reason);
        Assert.Empty(unadmitted.Shares);
        Assert.Contains("GATE-PARTNER-MASTER-REGISTRY", unadmitted.ExecutionGates);
        Assert.Equal(CampaignRewardFundingStatus.Blocked,
            CampaignRewardFundingPolicy.Calculate(Terms(b, [valid with { PlanScope = "campaign_default", BenefitId = null }]),
                b, Facts, false, amount, portions).Status);
        var standalone = CampaignRewardFundingPolicy.Calculate(Terms(b, [Platform]), b, Facts, false, amount, portions);
        Assert.Equal(CampaignRewardFundingStatus.Provisional, standalone.Status);
        Assert.False(standalone.Marketplace);
        Assert.Null(Assert.Single(standalone.Shares).ProviderPartyId);
    }

    [Fact]
    public void Unknown_or_unattributed_cost_never_creates_funding_and_points_are_not_free()
    {
        var b = Benefit();
        var terms = Terms(b, [Shared], owner: SellerA);
        Assert.Equal(CampaignRewardFundingStatus.Blocked, CampaignRewardFundingPolicy.Calculate(terms, b, Facts,
            true, new(10, 0, 0, 0, 0), [Goods(SellerB, 10, 10)]).Status);
        Assert.Equal(CampaignRewardFundingStatus.Blocked, CampaignRewardFundingPolicy.Calculate(terms, b, Facts,
            true, new(20, 0, 0, 0, 0), [Goods(SellerA, 10, 10)]).Status);
        Assert.Equal(CampaignRewardFundingStatus.Blocked, CampaignRewardFundingPolicy.Calculate(terms, b, Facts,
            true, new(null, 0, 0, 0, 0), []).Status);
        var loyalty = CampaignRewardFundingPolicy.Calculate(terms, b, Facts, true, new(0, 0, 0, 0, 10), []);
        Assert.Equal(CampaignRewardFundingStatus.Blocked, loyalty.Status);
        Assert.Contains("GATE-LOYALTY-PROGRAM-FUNDING", loyalty.ExecutionGates);
        Assert.Empty(loyalty.Shares);
        Assert.Equal(CampaignRewardFundingStatus.NotRequiredForZeroAward, CampaignRewardFundingPolicy.Calculate(
            terms, b, Facts, true, new(0, 0, 0, 0, 0), []).Status);
    }

    [Fact]
    public void Gift_cost_keeps_approved_effective_commitment_shares_and_actual_supplier_not_paid_seller()
    {
        var b = Benefit("gift_product");
        var original = new CampaignRewardGiftCommitment(Id(300), b.BenefitId, Id(301), null, "offer",
            Id(302), null, null, 1m, SellerB, "marketplace", Shared.PlanId, "IR", "IRR", 0, 1,
            Id(303), 100, 100, At,
            [new(Id(304), Id(101), 0, "platform", null, 3000, 30),
                new(Id(305), Id(102), 1, "seller", null, 7000, 70)]);
        var effective = original with { CommitmentId = Id(310), ReferenceOfferId = Id(311), PriceId = Id(312),
            UnitPriceMinor = 200, TotalMinor = 200, Shares =
            [new(Id(313), Id(101), 0, "platform", null, 3000, 60),
                new(Id(314), Id(102), 1, "seller", null, 7000, 140)] };
        var agreementFingerprint = new string('b', 64);
        var binding = new CampaignRewardEffectiveGift(original, effective, Id(320), effective.CommitmentId, agreementFingerprint, 1);
        var row = new CampaignRewardGiftAwardRow(Id(301), null, original.CommitmentId, effective.CommitmentId,
            Id(320), effective.CommitmentId, agreementFingerprint, 1, SellerB, Shared.PlanId,
            "marketplace", "offer", effective.ReferenceOfferId, null, null, null, effective.PriceId,
            1m, 2m, 200, 200, 400,
            [new(Id(313), Id(101), 0, "platform", null, 3000, 60, 120),
                new(Id(314), Id(102), 1, "seller", null, 7000, 140, 280)], []);
        var terms = Terms(b, [Shared]) with { Gifts = [original] };
        var facts = Facts with { Gifts = [binding] };
        var vector = new CampaignRewardCostVector(0, 0, 400, 0, 0);
        var portion = new CampaignRewardCostPortion(CampaignRewardCostDimension.GiftCost, 400, SellerB, Gift: row);
        var result = CampaignRewardFundingPolicy.Calculate(terms, b, facts, true, vector, [portion]);
        Assert.Equal(CampaignRewardFundingStatus.Provisional, result.Status);
        Assert.Equal(400L, result.Shares.Sum(s => s.Minor));
        var seller = result.Shares.Single(s => s.PartyType == "seller");
        Assert.Equal(280L, seller.Minor);
        Assert.Equal(SellerB, seller.ProviderPartyId);
        Assert.Equal(effective.CommitmentId, seller.EffectiveCommitmentId);
        Assert.Equal(Id(314), seller.FrozenShareId);
        Assert.Equal(0L, row.CustomerChargeMinor);
        var stamp = new CampaignRewardScopeStamp(Id(999), 2, terms.CampaignId, terms.RevisionId,
            terms.TermsFingerprint, "IRR", 0, [Id(10)]);
        var limits = CampaignRewardLimitPolicy.Prepare(terms, stamp);
        var giftCalculation = new CampaignRewardGiftCalculation(terms.RevisionId, terms.TermsFingerprint,
            "IRR", 0, stamp.MatchedLineIds, 2, null, 400, [row], []);
        var giftSource = new CampaignRewardGiftProposal(b.BenefitId, CampaignRewardGoodsStatus.Calculated,
            "GIFT_PROPOSAL_NOT_ADMITTED", giftCalculation, []);
        var cost = new CampaignRewardCostProposal(stamp, b.BenefitId, CampaignRewardDeferredStatus.Calculated,
            "INDEPENDENT_COST_NOT_ADMITTED", vector, [portion], result);
        bool Matches(CampaignRewardCostProposal actual) => CampaignRewardCostPolicy.MatchesIndependentFunding(
            terms, facts, true, limits, [actual], [giftSource], []);
        Assert.True(Matches(cost));
        foreach (var forged in new[]
        {
            seller with { GiftRowId = Id(999) },
            seller with { EffectiveCommitmentId = original.CommitmentId },
            seller with { FrozenShareId = Id(304) }
        })
            Assert.False(Matches(cost with { Funding = result with {
                Shares = result.Shares.Select(s => s == seller ? forged : s).ToArray() } }));
        Assert.False(Matches(cost with { Portions = [portion with { Gift = row with { OriginalCommitmentId = Id(999) } }] }));

        Assert.Equal(CampaignRewardFundingStatus.Blocked, CampaignRewardFundingPolicy.Calculate(terms, b, facts,
            true, vector, [portion with { Gift = row with { EffectiveCommitmentId = original.CommitmentId } }]).Status);
        Assert.Equal(CampaignRewardFundingStatus.Blocked, CampaignRewardFundingPolicy.Calculate(terms, b, facts,
            true, vector, [portion with { Gift = row with { Shares = row.Shares.Reverse().ToArray() } }]).Status);
    }
}
