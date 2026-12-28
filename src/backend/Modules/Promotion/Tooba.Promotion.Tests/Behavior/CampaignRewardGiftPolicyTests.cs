using Tooba.BuildingBlocks;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignRewardGiftPolicyTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly DateTimeOffset At = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Seller = Id(700);
    private static readonly Guid Unit = Id(701);

    private static EligibilityPurchase Purchase(int line, int offer, decimal quantity, decimal price,
        int precision = 0, decimal? step = null, Guid? unit = null, int? priceKey = null)
    {
        var offerId = Id(1000 + offer);
        var variantId = Id(2000 + offer);
        var priceId = Id(3000 + (priceKey ?? offer));
        return new EligibilityPurchase(Id(line), offerId, Seller, variantId, Id(4000 + offer),
            quantity, price, price * quantity, null, PriceId: priceId)
        {
            RewardFacts = new(Id(line), new(unit ?? Unit, precision, step, QuantityRoundingMode.Nearest),
                new(offerId, variantId, Seller, true, false, null), null,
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

    private static BenefitInput Matrix(SetPriceTargetInput[] targets, string binding) =>
        new(BenefitId: Id(1), Form: "single", Family: "set_price", TierBasis: null, TierMode: null,
            QuantityPrecision: null, ReceiptMode: "once", RepeatStep: null, RepeatCap: null,
            PercentageBps: null, AmountMinor: null, FixedMode: null, SetPriceVariant: "unit",
            BundleId: null, BundleRevision: null, BundleCompositionMode: null, ChooseNCount: null,
            BundlePriceMinor: null, ChooseCount: null, ShippingDiscountKind: null, ShippingMethodScope: null,
            ShippingPercentageBps: null, ShippingAmountMinor: null, CreditVersion: null, CreditKind: null,
            CreditPercentageBps: null, CreditAmountMinor: null, CreditExpiryKind: null, CreditExpiryDays: null,
            LoyaltyVersion: null, LoyaltyAwardMode: null, LoyaltyFixedPoints: null, LoyaltyIncrementMinor: null,
            LoyaltyPointsPerIncrement: null, GiftItems: [], SetPriceTargets: targets, CombinationItems: [],
            ShippingMethods: [], Tiers: [], Caps: [], SetPriceScopeMode: "items", SetPriceScopeBinding: binding);



    private static BenefitInput Gift(params GiftRowInput[] rows) => Matrix([], "") with
    {
        Family = "gift_product", SetPriceVariant = null, SetPriceScopeMode = null, SetPriceScopeBinding = null,
        GiftItems = rows, ReceiptMode = "repeating", RepeatStep = 30
    };

    private static GiftRowInput Offer(int row, int offer, decimal qty) => new(Id(row), "offer", Id(1000 + offer), null, null, qty);

    private static CampaignRewardSupplyComponent Component(int offer, decimal units, decimal available,
        int precision = 0, decimal? step = null, Guid? uom = null) =>
        new(new(Id(1000 + offer), Id(2000 + offer), Seller, false, true, available), units,
            new(uom ?? Unit, precision, step, QuantityRoundingMode.Nearest), "Seller", Id(800), 100);

    private static CampaignRewardGiftSupply Supply(CampaignRewardGiftCommitment g, params CampaignRewardSupplyComponent[] components) =>
        new(g.CommitmentId, g.BundleId is null ? null : new string('b', 64), components, null, g.BundleId, g.BundleRevision);

    private static (CampaignRewardSnapshotTerms Terms, CampaignRewardCandidateFacts Facts) Setup(
        BenefitInput b, CampaignRewardPaidMoneyBasis paid, long unitValue = 5)
    {
        var plan = new FundingPlanInput(Id(80), "campaign_default", null, "seller", [new(Id(81), "seller", null, null)]);
        var rows = b.GiftItems.Select(r => (Row: r, Tier: false))
            .Concat(b.Tiers.SelectMany(t => t.Gifts.Select(r => (Row: r, Tier: true)))).ToArray();
        var commitments = rows.Select((r, n) =>
        {
            long frozen = CampaignContractRules.ComputeAuthorizedGiftValueMinor(unitValue, r.Row.Quantity,
                r.Row.RowKind == "bundle" ? "per_package" : "per_unit");
            return new CampaignRewardGiftCommitment(Id(500 + n), b.BenefitId,
                r.Tier ? (Guid?)null : r.Row.RowId, r.Tier ? r.Row.RowId : (Guid?)null, r.Row.RowKind,
                r.Row.OfferId!.Value, r.Row.BundleId, r.Row.BundleRevision, r.Row.Quantity, Seller, "supplier",
                plan.PlanId, "IR", "IRR", 0, 1, Id(600 + n), unitValue, frozen, At,
                [new(Id(900 + n), Id(81), 0, "seller", null, 10000, frozen)]);
        }).ToArray();
        var terms = new CampaignRewardSnapshotTerms(1, 1, Id(30), Id(31), Seller, new string('a', 64),
            Id(32), Id(33), 1, 0, new("IRR", null, [b], [plan], null), false, commitments);
        var facts = new CampaignRewardCandidateFacts(0, QuantityRoundingMode.Nearest, [], [],
            commitments.Select(g => new CampaignRewardEffectiveGift(g, g, null, null, null, null)).ToArray(),
            [], new Dictionary<Guid, decimal>(), PaidMoneyBasis: paid);
        return (terms, facts);
    }

    private static CampaignRewardGiftProposal Calc(CampaignRewardSnapshotTerms terms, CampaignRewardCandidateFacts f,
        IReadOnlyList<CampaignRewardTierProposal>? tiers = null, bool marketplace = true)
    {
        var ids = f.PaidMoneyBasis!.Groups.SelectMany(g => g.Lines).Select(l => l.LineId).ToArray();
        return Assert.Single(CampaignRewardGiftPolicy.CalculateIndependent(terms, f, ids, tiers ?? [], marketplace, "IR", 1));
    }

    [Theory]
    [InlineData(29, 0)] [InlineData(30, 1)] [InlineData(59, 1)] [InlineData(60, 2)]
    [InlineData(90, 3)] [InlineData(100, 3)]
    public void Repeating_witness_frozen_value_single_round_and_gift_only_offer(int quantity, int count)
    {
        var b = Gift(Offer(10, 2, 0.25m));
        var (terms, facts) = Setup(b, Paid(Purchase(50, 1, quantity, 100)));
        facts = facts with { GiftSupply = [Supply(terms.Gifts[0], Component(2, 1, 100, 2, 0.25m))] };
        var required = CampaignRewardGiftPolicy.RequiredMandatoryCommitments(terms, facts.PaidMoneyBasis, [Id(50)], []);
        Assert.Equal(count == 0 ? 0 : 1, required.Count);
        if (count == 0) Assert.Empty(CampaignRewardFactsReader.MandatoryGiftGates(terms, [], [], required));
        else Assert.Contains("GIFT_SUPPLIER_OR_AGREEMENT_UNPROVED", CampaignRewardFactsReader.MandatoryGiftGates(terms, [], [], required));
        var result = Calc(terms, facts);
        Assert.Equal((long)count, result.Calculation!.Repetitions!.Value);
        Assert.Equal(0L, result.Calculation.CustomerChargeMinor);
        if (count == 0) { Assert.Empty(result.Calculation.Rows); return; }
        var row = Assert.Single(result.Calculation.Rows);
        Assert.Equal(count * 0.25m, row.ProposedQuantity);
        Assert.Equal(CampaignContractRules.ComputeAuthorizedGiftValueMinor(5, count * 0.25m, "per_unit"), row.ProposedCostMinor);
        Assert.Equal(row.ProposedCostMinor, Assert.Single(row.Shares).ProposedMinor);
        Assert.Equal(terms.Gifts[0].PriceId, row.PriceId);
        Assert.Contains("GATE-GIFT-SUPPLY-VALUATION-CONTRACT", result.ExecutionGates);
    }

    [Fact]
    public void All_rows_and_natural_count_cap_keep_complete_set_and_check_full_shared_stock()
    {
        var b = Gift(Offer(10, 2, 2), Offer(11, 3, 3));
        var (terms, facts) = Setup(b, Paid(Purchase(50, 1, 60, 100)));
        facts = facts with { GiftSupply = [Supply(terms.Gifts[0], Component(2, 1, 10)), Supply(terms.Gifts[1], Component(3, 1, 10))],
            PaidOfferDemand = new Dictionary<Guid, decimal> { [Id(1002)] = 7 } };
        Assert.Equal("GIFT_UNAVAILABLE", Calc(terms, facts).Reason); // 7 + 4 > 10, no partial grant
        Assert.Null(Calc(terms, facts).Calculation);
        var capped = terms with { Document = terms.Document with { Benefits = [b with { Caps = [new(b.BenefitId, "count", 9)] }] } };
        var c = Calc(capped, facts).Calculation!;
        Assert.Equal(1L, c.Repetitions!.Value);
        Assert.Equal(new decimal[] { 2, 3 }, c.Rows.Select(r => r.ProposedQuantity).ToArray());
        Assert.Equal(9m, c.Demand.Single(d => d.OfferId == Id(1002)).PaidQuantity + c.Demand.Single(d => d.OfferId == Id(1002)).GiftQuantity);
        var mixed = facts with { GiftSupply = [facts.GiftSupply![0], Supply(terms.Gifts[1], Component(3, 1, 10, uom: Id(999)))] };
        Assert.Equal("GIFT_CAP_UNIT_AMBIGUOUS", Calc(capped, mixed).Reason);
        var zero = terms with { Document = terms.Document with { Benefits = [b with { Caps = [new(b.BenefitId, "count", 0)] }] } };
        Assert.Empty(Calc(zero, facts).Calculation!.Rows);
    }

    [Fact]
    public void Bundle_and_direct_gift_share_components_but_reference_is_not_an_extra_line()
    {
        var b = Gift(Offer(10, 2, 2), new(Id(11), "bundle", Id(1002), Id(5001), 2, 2));
        var (terms, facts) = Setup(b, Paid(Purchase(50, 1, 60, 100)));
        facts = facts with { GiftSupply = [Supply(terms.Gifts[0], Component(2, 1, 20)),
            Supply(terms.Gifts[1], Component(2, 2, 20), Component(3, 1, 20))],
            PaidOfferDemand = new Dictionary<Guid, decimal> { [Id(1002)] = 9 } };
        Assert.Equal("GIFT_UNAVAILABLE", Calc(terms, facts).Reason); // 9 + 4 + 8 = 21
        facts = facts with { PaidOfferDemand = new Dictionary<Guid, decimal> { [Id(1002)] = 8 } };
        var result = Calc(terms, facts).Calculation!;
        Assert.Equal(12m, result.Demand.Single(d => d.OfferId == Id(1002)).GiftQuantity);
        Assert.Equal(4m, result.Rows.Single(r => r.RowKind == "bundle").ProposedQuantity);
        Assert.Equal(40L, result.ProposedCostMinor); // two offers and two packs per set, repeated twice
        Assert.Equal(0L, result.CustomerChargeMinor);
    }

    [Fact]
    public void Missing_or_contradictory_owner_commitment_and_unit_facts_block()
    {
        var b = Gift(Offer(10, 2, 1));
        var (terms, f) = Setup(b, Paid(Purchase(50, 1, 60, 100)));
        var supply = Supply(terms.Gifts[0], Component(2, 1, 100));
        f = f with { GiftSupply = [supply] };
        Assert.NotNull(Calc(terms, f).Calculation);
        var component = supply.Components[0];
        foreach (var invalid in new[]
        {
            f with { PaidOfferDemand = null }, f with { Gifts = [] },
            f with { GiftSupply = [supply with { Components = [component with { Offer = component.Offer with { GiftEligible = false } }] }] },
            f with { GiftSupply = [supply with { Components = [component with { Offer = component.Offer with { SellerId = Id(999) } }] }] },
            f with { GiftSupply = [supply with { Components = [component with { PhysicalWeightGrams = null }] }] },
            f with { Gifts = [f.Gifts![0] with { Effective = f.Gifts[0].Effective with { UnitPriceMinor = 100 } }] }
        })
        {
            var blocked = Calc(terms, invalid);
            Assert.Equal(CampaignRewardGoodsStatus.Blocked, blocked.Status);
            Assert.Null(blocked.Calculation);
        }
    }

    [Fact]
    public void Reached_tier_cap_suppresses_whole_row_and_keeps_cash_separate()
    {
        var gift = Offer(10, 2, 2);
        var tier = new TierInput(Id(101), "quantity", 1, 100, null, null, [new(Id(103), "fixed", null, 100)],
            [gift], [new(Id(104), "gift_row", null, gift.RowId, "count", 1)]);
        var b = Gift() with { Form = "tiered", Family = null, ReceiptMode = null, RepeatStep = null,
            TierBasis = "quantity", TierMode = "final", QuantityPrecision = 0, Tiers = [tier] };
        var paid = Paid(Purchase(50, 1, 60, 100));
        var (terms, facts) = Setup(b, paid);
        facts = facts with { GiftSupply = [Supply(terms.Gifts[0], Component(2, 1, 100))] };
        var tiers = CampaignRewardTierScopedPolicy.CalculateIndependent([b], paid, [Id(50)], Seller);
        Assert.Equal(100L, tiers[0].Calculation!.Tier.ProposedMoneyMinor);
        Assert.Empty(CampaignRewardGiftPolicy.RequiredMandatoryCommitments(terms, paid, [Id(50)], tiers));
        Assert.Empty(Calc(terms, facts, tiers).Calculation!.Rows);
        b = b with { Tiers = [tier with { Caps = [] }] };
        terms = terms with { Document = terms.Document with { Benefits = [b] } };
        tiers = CampaignRewardTierScopedPolicy.CalculateIndependent([b], paid, [Id(50)], Seller);
        var row = Assert.Single(Calc(terms, facts, tiers).Calculation!.Rows);
        Assert.Equal(Id(101), row.TierId!.Value);
        Assert.Equal(2m, row.ProposedQuantity);
        Assert.Equal(10L, row.ProposedCostMinor);
    }

    [Fact]
    public void Approved_supplier_overlay_uses_effective_frozen_value_and_funding_shares_only()
    {
        var b = Gift(Offer(10, 2, 0.25m));
        var (terms, f) = Setup(b, Paid(Purchase(50, 1, 90, 100)));
        var plan = new FundingPlanInput(Id(80), "campaign_default", null, "shared",
            [new(Id(81), "platform", null, 6000), new(Id(82), "seller", null, 4000)]);
        var original = terms.Gifts[0] with { Authority = "marketplace",
            Shares = [new(Id(900), Id(81), 0, "platform", null, 6000, 1),
                new(Id(901), Id(82), 1, "seller", null, 4000, 0)] };
        var effective = original with { CommitmentId = Id(550), ReferenceOfferId = Id(1003),
            PriceId = Id(650), UnitPriceMinor = 7, TotalMinor = 2,
            Shares = [new(Id(902), Id(81), 0, "platform", null, 6000, 1),
                new(Id(903), Id(82), 1, "seller", null, 4000, 1)] };
        terms = terms with { SellerPartyId = null, Gifts = [original],
            Document = terms.Document with { FundingPlans = [plan] } };
        var binding = new CampaignRewardEffectiveGift(original, effective, Id(7001), effective.CommitmentId,
            new string('c', 64), 2);
        f = f with { Gifts = [binding], GiftSupply = [Supply(effective, Component(3, 1, 100, 2, 0.25m))] };
        var row = Assert.Single(Calc(terms, f).Calculation!.Rows);
        Assert.Equal(original.CommitmentId, row.OriginalCommitmentId);
        Assert.Equal(effective.CommitmentId, row.EffectiveCommitmentId);
        Assert.Equal(effective.PriceId, row.PriceId);
        Assert.Equal(5L, row.ProposedCostMinor);
        Assert.Equal(new long[] { 3, 2 }, row.Shares.Select(s => s.ProposedMinor).ToArray());
        Assert.Equal("GIFT_COMMITMENT_UNPROVED", Calc(terms, f with
            { Gifts = [binding with { SupplierRequestId = null }] }).Reason);
        Assert.Equal("GIFT_COMMITMENT_UNPROVED", Calc(terms, f with
            { Gifts = [binding with { AgreementId = null }] }).Reason);
    }

    [Fact]
    public void Gift_only_explicit_owner_proof_and_final_fence()
    {
        var channel = SalesChannel.Marketplace;
        var offer = new OfferReference(Id(1002), Id(2002), Seller, channel, OfferStatus.Active, null,
            FulfillmentResponsibility: OfferFulfillmentResponsibility.Seller, FulfillmentShippingTypeId: Id(800));
        var proof = new OfferIdentityCapabilityFact(offer, new(Id(1002), true, false, true, true));
        Assert.True(CampaignRewardSupplyReader.TryGiftOwnerProof(offer.OfferId, channel, proof, out _));
        Assert.False(CampaignRewardSupplyReader.TryGiftOwnerProof(offer.OfferId, channel, proof with
        { Capability = proof.Capability with { GiftCapable = false } }, out _));
        Assert.False(CampaignRewardSupplyReader.TryGiftOwnerProof(offer.OfferId, channel, proof with
        { Identity = offer with { FulfillmentShippingTypeId = null } }, out _));
        var (terms, f) = Setup(Gift(Offer(10, 2, 1)), Paid(Purchase(50, 1, 60, 100)));
        f = f with { GiftSupply = [Supply(terms.Gifts[0], Component(2, 1, 100))] };
        var proposal = Calc(terms, f);
        var decision = new CampaignCartEligibilityDecision("IRR", terms.CampaignId, terms.PromotionId, 1,
            terms.RevisionId, terms.PromotionVersionId, 1, terms.TermsFingerprint, true, "ELIGIBLE", [Id(50)], [], [], []);
        // Keep exact constructor order independent of the S12 DTO's historical property ordering.
        decision = decision with { RevisionId = terms.RevisionId, TermsFingerprint = terms.TermsFingerprint };
        Assert.True(CampaignRewardBatchReader.ProposalsMatch(decision, 0, [], [], [], [], [proposal]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision with { LineIds = [Id(51)] }, 0, [], [], [], [], [proposal]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision with { RevisionId = Id(999) }, 0, [], [], [], [], [proposal]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision with { TermsFingerprint = "stale" }, 0, [], [], [], [], [proposal]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision, 2, [], [], [], [], [proposal]));
    }
}
