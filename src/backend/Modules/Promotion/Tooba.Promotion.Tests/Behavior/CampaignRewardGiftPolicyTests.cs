using Tooba.BuildingBlocks;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardGiftPolicyTests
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

    private static CampaignRewardWorkBudget SelectedBudget() => new(new(100000, 4000000));

    private static CampaignSelectedMerchandiseBasis SelectedBasis(params EligibilityPurchase[] paid) =>
        CampaignSelectedMerchandiseBasisCompiler.Prepare(new CampaignPolicyScope("test", ToobaEdition.Marketplace,
            null, Id(880), "IR"), Id(881), 7, At, "IRR", 0, QuantityRoundingMode.Nearest,
            paid, SelectedBudget(), default).Basis!;

    private static CampaignSelectedMerchandiseCampaign SelectedSource(CampaignSelectedMerchandiseBasis basis,
        CampaignRewardSnapshotTerms terms, params Guid[] matched)
    {
        var candidate = new CampaignCompositionCandidate(new(terms.CampaignId, terms.RevisionId), 1,
            terms.TermsFingerprint, basis.Money.Currency, Seller, true,
            terms.Document.Benefits.Select(b => b.BenefitId).ToArray(), matched, [Seller], true, [], [], null);
        return new(candidate, terms, new Dictionary<Guid, CampaignRewardSetPriceMatrixProof>());
    }

    private static CampaignSelectedMerchandiseScope SelectedScope(CampaignSelectedMerchandiseBasis basis,
        CampaignSelectedMerchandiseCampaign source, IReadOnlyDictionary<Guid, long>? remaining = null)
    {
        Assert.True(CampaignSelectedMerchandiseCalculator.TryProject(basis, source.Candidate,
            remaining ?? CampaignSelectedMerchandiseCalculator.InitialRemaining(basis, SelectedBudget(), default),
            SelectedBudget(), default, out var scope));
        return scope!;
    }

    [Fact]
    public void Selected_tier_gift_uses_actual_reached_intent_and_full_read_covers_previously_unreached_tier()
    {
        var p = Purchase(50, 1, 60, 100);
        var whole = SelectedBasis(p);
        var low = new TierInput(Id(101), "quantity", 1, 30, null, null,
            [new(Id(103), "fixed", null, 10)], [Offer(10, 2, 1)], []);
        var high = new TierInput(Id(102), "quantity", 31, 100, null, null,
            [new(Id(104), "fixed", null, 20)], [Offer(11, 3, 1)], []);
        var benefit = Gift() with { Form = "tiered", Family = null, ReceiptMode = null, RepeatStep = null,
            TierBasis = "quantity", TierMode = "final", QuantityPrecision = 0, Tiers = [low, high] };
        var (terms, facts) = Setup(benefit, whole.Money);
        facts = facts with { GiftSupply = [Supply(terms.Gifts[0], Component(2, 1, 10)),
            Supply(terms.Gifts[1], Component(3, 1, 10))] };
        var source = SelectedSource(whole, terms, p.LineId);
        var independent = CampaignRewardTierScopedPolicy.CalculateIndependent([benefit], whole.Money, [p.LineId], Seller);
        var needed = CampaignRewardGiftPolicy.RequiredMandatoryCommitments(terms, whole.Money, [p.LineId], independent);
        Assert.Equal(terms.Gifts[1].CommitmentId, Assert.Single(needed));
        Assert.Equal(2, CampaignRewardGiftPolicy.RequiredCompositionMandatoryCommitments(terms, needed).Count);

        // Test-only ledger: an earlier exact 30-unit consumption leaves 30 native units,
        // with untouched original base 3000. The tier reaches the lower row, not the S13 row.
        var group = Assert.Single(whole.Money.Groups);
        var line = Assert.Single(group.Lines);
        var authority = new CampaignCompositionAuthorityFacts(true, whole.Scope, whole.CartId, whole.CartVersion,
            whole.Money.Currency, whole.EvaluatedAt, new string('b', 64), 6000, null,
            [new(new(CampaignCompositionResourceKind.PaidLine, Seller, p.LineId), 0, 60, "TEST", [])]);
        var ledger = CampaignSelectedQuantityFence.Create(whole, authority, SelectedBudget(), default)!;
        var earlier = new CampaignRewardGoodsLine(p.LineId, Seller, group.Key.Price.PriceId,
            group.Key.OfferId, group.Key.ProductId, null, 0, 60, 30, 6000, 6000, 300, 5700);
        Assert.True(ledger.TryRecord([earlier], 300, false, SelectedBudget(), default, out _));
        var full = SelectedScope(whole, source, new Dictionary<Guid, long> { [p.LineId] = 5700 });
        Assert.True(CampaignSelectedResidualMerchandise.TryPrepare(full, ledger, SelectedBudget(), default, out var residual));
        var selectedTier = CampaignRewardTierScopedPolicy.CalculateSelected(benefit, residual!.Original,
            [p.LineId], Seller, residual.RemainingByLine);
        Assert.Equal(low.TierId, Assert.Single(selectedTier.Calculation!.Tier.ReachedTiers).TierId);
        var step = new CampaignSelectedMerchandiseStep(new(source.Candidate.Id, benefit.BenefitId),
            CampaignSelectedMerchandiseFamily.Tier, 10, [], [], Tier: selectedTier, TierGiftArithmeticScope: residual);
        CampaignSelectedGiftResult Run(CampaignRewardCandidateFacts f, CampaignSelectedMerchandiseStep t) =>
            CampaignSelectedGiftCalculator.Calculate(whole, source, benefit.BenefitId, residual, f, null, t,
                1, SelectedBudget(), default);
        var actual = Run(facts, step);
        Assert.Equal(CampaignSelectedGiftStatus.Prepared, actual.Status);
        Assert.True(actual.Recalculation!.ReusesMonetaryTierApplication);
        var award = Assert.Single(actual.Recalculation.Calculation.Rows);
        Assert.Equal(low.TierId, award.TierId);
        Assert.Equal(terms.Gifts[0].CommitmentId, award.EffectiveCommitmentId);
        Assert.Equal(0L, actual.Recalculation.Calculation.CustomerChargeMinor);
        Assert.Null(Run(facts with { GiftSupply = [facts.GiftSupply![1]] }, step).Recalculation);
        Assert.Null(Run(facts, step with { Tier = independent[0] }).Recalculation);
        Assert.Null(Run(facts, step with { TierGiftArithmeticScope = full }).Recalculation);
    }

    [Fact]
    public void Selected_choice_uses_exact_explicit_selection_without_substituting_unselected_options()
    {
        var p = Purchase(50, 1, 60, 100);
        var whole = SelectedBasis(p);
        var b = Gift(Offer(10, 2, 1), Offer(11, 3, 1)) with
            { Family = "gift_choice", ReceiptMode = "once", RepeatStep = null, ChooseCount = 1 };
        var (terms, facts) = Setup(b, whole.Money);
        facts = facts with { GiftSupply = [Supply(terms.Gifts[0], Component(2, 1, 10)),
            Supply(terms.Gifts[1], Component(3, 1, 10))] };
        var source = SelectedSource(whole, terms, p.LineId);
        var scope = SelectedScope(whole, source);
        CampaignSelectedGiftResult Run(CampaignRewardGiftChoiceRequest? choice) =>
            CampaignSelectedGiftCalculator.Calculate(whole, source, b.BenefitId, scope, facts, choice,
                null, 1, SelectedBudget(), default);
        Assert.Equal(CampaignSelectedGiftStatus.ChoiceRequired, Run(null).Status);
        var request = new CampaignRewardGiftChoiceRequest(terms.CampaignId, terms.RevisionId, terms.TermsFingerprint,
            b.BenefitId, [new(b.GiftItems[1].RowId, terms.Gifts[1].CommitmentId)]);
        var result = Run(request);
        Assert.Equal(CampaignSelectedGiftStatus.Prepared, result.Status);
        Assert.Equal(terms.Gifts[1].CommitmentId, Assert.Single(result.Recalculation!.Calculation.Rows).EffectiveCommitmentId);
        Assert.Null(Run(request with { Selections = [new(b.GiftItems[1].RowId, terms.Gifts[0].CommitmentId)] }).Recalculation);
        Assert.Null(Run(request with { TermsFingerprint = new string('c', 64) }).Recalculation);
    }

    [Fact]
    public void Fresh_gifts_share_one_paid_stock_baseline_and_never_merge_conflicting_owner_facts()
    {
        var p = Purchase(50, 1, 60, 100);
        var q = Purchase(51, 3, 60, 100);
        var paidGift = Purchase(52, 2, 1, 5);
        var whole = SelectedBasis(p, q, paidGift);
        var b = Gift(Offer(10, 2, 1));
        CampaignSelectedGiftRecalculation Reprice(EligibilityPurchase purchase, int number, decimal available, decimal paid)
        {
            var (baseTerms, facts) = Setup(b, Paid(purchase));
            var commitment = baseTerms.Gifts[0] with { CommitmentId = Id(500 + number) };
            var terms = baseTerms with { CampaignId = Id(30 + number), RevisionId = Id(40 + number),
                Gifts = [commitment] };
            facts = facts with { Gifts = [new(commitment, commitment, null, null, null, null)],
                GiftSupply = [Supply(commitment, Component(2, 1, available))],
                PaidOfferDemand = new Dictionary<Guid, decimal> { [Id(1002)] = paid } };
            var source = SelectedSource(whole, terms, purchase.LineId);
            var result = CampaignSelectedGiftCalculator.Calculate(whole, source, b.BenefitId,
                SelectedScope(whole, source), facts, null, null, 1, SelectedBudget(), default);
            Assert.Equal(CampaignSelectedGiftStatus.Prepared, result.Status);
            return result.Recalculation!;
        }
        bool Merge(CampaignSelectedGiftRecalculation[] rows, out CampaignSelectedGiftAggregate? aggregate) =>
            CampaignSelectedGiftDemandPolicy.TryAggregate(whole, rows, SelectedBudget(), default, out aggregate);
        var a = Reprice(p, 1, 4, 1);
        var other = Reprice(q, 2, 4, 1);
        Assert.True(Merge([a], out _));
        Assert.True(Merge([other], out _));
        Assert.False(Merge([a, other], out _)); // 1 paid + 2 + 2 gifts > 4
        a = Reprice(p, 1, 5, 1);
        other = Reprice(q, 2, 5, 1);
        Assert.True(Merge([a, other], out var aggregate));
        Assert.Equal(20L, aggregate!.ProposedCostMinor);
        var pool = Assert.Single(aggregate.Demand);
        Assert.Equal(1m, pool.PaidQuantity);
        Assert.Equal(4m, pool.AdditionalGiftQuantity);
        Assert.False(Merge([a, Reprice(q, 2, 6, 1)], out _));
        Assert.False(Merge([Reprice(p, 1, 5, 0)], out _)); // proof ignored actual paid Offer
        Assert.False(Merge([a, a], out _));
    }

    [Fact]
    public void Final_gift_sidecar_retains_exact_choice_and_freezes_owner_facts_not_independent_math()
    {
        var p = Purchase(50, 1, 60, 100);
        var whole = SelectedBasis(p);
        var b = Gift(Offer(10, 2, 1)) with
            { Family = "gift_choice", ReceiptMode = "once", RepeatStep = null, ChooseCount = 1 };
        var (terms, facts) = Setup(b, whole.Money);
        var components = new List<CampaignRewardSupplyComponent> { Component(2, 1, 10) };
        var demand = new Dictionary<Guid, decimal> { [Id(1002)] = 1 };
        facts = facts with { GiftSupply = [new(terms.Gifts[0].CommitmentId, null, components, null)],
            PaidOfferDemand = demand };
        var id = new CampaignCompositionCandidateId(terms.CampaignId, terms.RevisionId);
        var header = new CampaignCompositionRevisionHeader(id.RevisionId, id.CampaignId, 4,
            terms.TermsFingerprint, "IRR", Seller, "IR", true, false, At, null, At, At, At, null);
        var hash = new string('b', 64);
        var seed = new CampaignCompositionCandidateSeed(id, header, hash, [b.BenefitId], [p.LineId],
            [Seller], [], [], [], []);
        var d = new CampaignCartEligibilityDecision("IRR", id.CampaignId, id.RevisionId, 4,
            terms.PromotionId, terms.PromotionVersionId, terms.RuleVersion, terms.TermsFingerprint,
            true, "TEST", [p.LineId], [], [], []);
        var c = new CampaignRewardCandidatePreparation(d, "TEST", terms, hash, facts);
        var input = new CampaignCompositionBatchProjection(whole.CartId, whole.CartVersion, whole.EvaluatedAt,
            whole.Scope, [new("IRR", 0, [], [], [seed], [], null)]);
        var request = new CheckoutGiftSelection(id.CampaignId, id.RevisionId, terms.TermsFingerprint,
            b.BenefitId, b.GiftItems[0].RowId, terms.Gifts[0].CommitmentId, null);
        Assert.True(CampaignFullGiftChoices.TryCreate([request], SelectedBudget(), default, out var choices));
        CampaignCompositionBatchProjection? Attach(CampaignRewardCandidatePreparation candidate) =>
            CampaignCompositionGiftProofProjection.Attach(input, [candidate], choices!, 1, SelectedBudget(), default);
        var proof = Attach(c)!.Partitions.Single().Candidates.Single().GiftProofs!;
        components.Clear();
        demand.Clear();
        Assert.Equal(4L, proof.SourceRevisionNumber); // not CommercialRevision
        Assert.Equal(hash, proof.PayloadHash);
        Assert.Equal(terms.Gifts[0].CommitmentId, proof.Choices[b.BenefitId].Selections.Single().EffectiveCommitmentId);
        Assert.Single(proof.Facts.GiftSupply!.Single().Components);
        Assert.Equal(1m, proof.Facts.PaidOfferDemand![Id(1002)]);
        Assert.Null(proof.Facts.PaidMoneyBasis);
        Assert.Null(Attach(c with { PayloadHash = new string('c', 64) }));
    }

    private sealed class GiftStageVerifier(string gate) : ICampaignExecutionGateVerifier
    {
        public string GateId => gate;
        public CampaignGateEvidence? Verify(CampaignGateContext c, CampaignCompositionPolicySnapshot policy,
            CancellationToken token) => new(gate, c.CampaignId, c.RevisionId, c.CommercialRevision, c.Scope,
                policy.Identity, "TEST-ONLY-GATE", policy.EffectiveFrom, policy.EffectiveTo);
    }

    private static CampaignCompositionPolicySnapshot GiftStagePolicy(CampaignSelectedMerchandiseBasis basis,
        bool gift = true, bool tier = false, bool residual = false, bool directCap = false) =>
        CampaignCompositionPolicySnapshotFactory.Create(1, basis.Scope, "TEST-ONLY-APPROVAL", At.AddDays(-1), At.AddDays(1),
            new(CampaignCompetitionScope.CurrencyPartition, 4, CampaignCompositionObjective.MaximizeDirectPayableReduction,
                CampaignCompositionPriority.NoPriority, CampaignCompositionTie.BlockDifferentCommitments,
                CampaignPricePrecedence.SetPriceFirst, CampaignOverlapRule.DisallowSharedQuantity, 0,
                [CampaignDiscountFamily.Percentage, CampaignDiscountFamily.Fixed, CampaignDiscountFamily.Tier],
                residual ? CampaignResidualQuantityRule.ExactUnconsumedNativeScope : CampaignResidualQuantityRule.Unspecified,
                tier ? CampaignTierConsumptionRule.WholeAvailableScopeWithResidualThreshold : CampaignTierConsumptionRule.Unspecified,
                gift ? CampaignGiftConsumptionRule.WholeAvailableScope : CampaignGiftConsumptionRule.Unspecified,
                DirectOrderCap: directCap ? CampaignDirectOrderCapRule.UniqueMonetaryBenefitPerPhase : CampaignDirectOrderCapRule.Unspecified),
            SelectedBudget(), default);

    private static (CampaignSelectedMerchandiseCampaign Source, CampaignCompositionAuthorityFacts Authority,
        CampaignSelectedGiftOwnerEvidence Evidence) GiftStage(CampaignSelectedMerchandiseBasis whole,
        CampaignCompositionPolicySnapshot policy, EligibilityPurchase p, BenefitInput b)
    {
        var (terms, facts) = Setup(b, whole.Money);
        facts = facts with { GiftSupply = terms.Gifts.Select(g => Supply(g, Component(g.ReferenceOfferId == Id(1002) ? 2 : 3, 1, 100))).ToArray() };
        var source = SelectedSource(whole, terms, p.LineId);
        var id = source.Candidate.Id;
        var gates = CampaignExecutionGateCatalog.AlwaysRequired.Concat(CampaignExecutionGateCatalog.OwnerGates)
            .Concat(CampaignExecutionGateCatalog.LocalProofGates).Distinct(StringComparer.Ordinal).ToArray();
        var report = CampaignExecutionGatePolicy.Evaluate(new(id.CampaignId, id.RevisionId, 1, whole.Scope,
            policy.Identity, whole.EvaluatedAt), policy, gates, gates.Select(g => new GiftStageVerifier(g)).ToArray(),
            SelectedBudget(), default);
        source = source with { Candidate = source.Candidate with { RequiredGates = gates, Gates = report },
            PayloadHash = new string('c', 64) };
        var bindings = terms.Gifts.Select((g, i) => new CampaignSelectedGiftGrantBinding(g.BenefitId,
            (g.GiftItemId ?? g.TierGiftId)!.Value, g.CommitmentId, g.CommitmentId, g.SupplierPartyId,
            new(CampaignCompositionResourceKind.GrantDimension, Seller, Id(9000 + i), Dimension: CampaignPlanDimension.GiftCost),
            "TEST-ONLY-GRANT")).ToArray();
        var resources = whole.Money.Groups.SelectMany(g => g.Lines.Select(l => new CampaignCompositionResourceAuthority(
            new(CampaignCompositionResourceKind.PaidLine, g.Key.SellerId, l.LineId), g.Key.QuantityPrecision,
            l.ScaledQuantity, "TEST-ONLY-LINE", []))).Concat(bindings.Select(g => new CampaignCompositionResourceAuthority(
                g.Key, 0, 1, g.ProofReference, []))).ToArray();
        var authority = new CampaignCompositionAuthorityFacts(true, whole.Scope, whole.CartId, whole.CartVersion,
            whole.Money.Currency, whole.EvaluatedAt, new string('b', 64), whole.Money.TotalMinor, policy.Identity, resources, 1);
        var evidence = new CampaignSelectedGiftOwnerEvidence(id, 1, terms.TermsFingerprint, source.PayloadHash!, whole.Scope,
            whole.CartId, whole.CartVersion, whole.EvaluatedAt, whole.Money.Currency, authority.BaselineFingerprint,
            policy.Identity, 1, facts, new Dictionary<Guid, CampaignRewardGiftChoiceRequest>(), true, bindings);
        return (source, authority, evidence);
    }

    [Fact]
    public void Fresh_gift_phase_records_actual_native_and_owner_grant_slices_without_changing_payable()
    {
        var p = Purchase(50, 1, 60, 100);
        var whole = SelectedBasis(p);
        var policy = GiftStagePolicy(whole);
        var (source, authority, evidence) = GiftStage(whole, policy, p, Gift(Offer(10, 2, 1)));
        CampaignSelectedGiftPhaseResult Run(CampaignSelectedGiftOwnerEvidence e, CampaignSelectedMerchandiseCampaign? s = null) =>
            CampaignSelectedGiftPhase.Calculate(whole, authority, [s ?? source], policy, [e], SelectedBudget(), default);
        var result = Run(evidence);
        Assert.Equal(CampaignSelectedGiftPhaseStatus.Prepared, result.Status);
        var preview = result.Preview!;
        Assert.Equal(6000L, preview.Merchandise.RemainingMinor);
        Assert.Empty(preview.DeferredBenefits);
        Assert.Equal(10L, preview.Aggregate.ProposedCostMinor);
        var gift = Assert.Single(preview.Gifts);
        Assert.Equal(60L, Assert.Single(gift.PaidSlices).QuantityScaled);
        Assert.Equal(evidence.GrantBindings[0].Key, Assert.Single(gift.GrantSlices).Key);
        Assert.Equal(2m, Assert.Single(preview.Aggregate.Demand).AdditionalGiftQuantity);
        Assert.Equal(CampaignSelectedGiftPhaseReason.UnprovedGiftEvidence, Run(evidence with { CommercialRevision = 2 }).Reason);
        Assert.Null(Run(evidence with { PayloadHash = new string('d', 64) }).Preview);
        Assert.Null(Run(evidence with { SalesChannel = 2 }).Preview);
        Assert.Equal(CampaignSelectedGiftPhaseReason.GrantResourceUnproved, Run(evidence with { GrantBindings = [] }).Reason);
        Assert.Null(Run(evidence with { GrantBindingsComplete = false }).Preview);
        Assert.Null(Run(evidence with { GrantBindings = [evidence.GrantBindings[0] with { ProofReference = "STALE" }] }).Preview);
        var invariant = new CampaignCompositionExclusiveSlice(evidence.GrantBindings[0].Key, 0, 0, 1);
        Assert.NotNull(Run(evidence, source with { Candidate = source.Candidate with { InvariantClaims = [invariant] } }).Preview);
        var unapproved = GiftStagePolicy(whole, gift: false);
        Assert.NotEqual(unapproved.Fingerprint, policy.Fingerprint);
        var (other, auth, proof) = GiftStage(whole, unapproved, p, Gift(Offer(10, 2, 1)));
        Assert.Equal(CampaignSelectedGiftPhaseReason.GiftConsumptionUnproved,
            CampaignSelectedGiftPhase.Calculate(whole, auth, [other], unapproved, [proof], SelectedBudget(), default).Reason);
    }

    [Fact]
    public void Monetary_tier_gift_reuses_exact_application_and_does_not_consume_paid_line_twice()
    {
        var p = Purchase(50, 1, 60, 100);
        var whole = SelectedBasis(p);
        var policy = GiftStagePolicy(whole, gift: false, tier: true);
        var b = Gift() with { Form = "tiered", Family = null, ReceiptMode = null, RepeatStep = null,
            TierBasis = "quantity", TierMode = "final", QuantityPrecision = 0,
            Tiers = [new(Id(101), "quantity", 1, 100, null, null, [new(Id(103), "fixed", null, 10)],
                [Offer(10, 2, 1)], [])] };
        var (source, authority, evidence) = GiftStage(whole, policy, p, b);
        var result = CampaignSelectedGiftPhase.Calculate(whole, authority, [source], policy, [evidence], SelectedBudget(), default);
        Assert.Equal(CampaignSelectedGiftPhaseStatus.Prepared, result.Status);
        var preview = result.Preview!;
        Assert.Equal(5990L, preview.Merchandise.RemainingMinor);
        var tier = Assert.Single(preview.Merchandise.Steps);
        Assert.Equal(60L, Assert.Single(tier.QuantitySlices).QuantityScaled);
        var gift = Assert.Single(preview.Gifts);
        Assert.True(gift.Recalculation.ReusesMonetaryTierApplication);
        Assert.Same(tier.TierGiftArithmeticScope, gift.Recalculation.ArithmeticScope);
        Assert.Empty(gift.PaidSlices);
        Assert.Single(gift.GrantSlices);
        Assert.Empty(preview.DeferredBenefits);
    }

    [Fact]
    public void Zero_award_never_consumes_resources_but_must_not_leave_a_false_grant_invariant()
    {
        var p = Purchase(50, 1, 29, 100);
        var whole = SelectedBasis(p);
        var policy = GiftStagePolicy(whole, gift: false);
        var (source, authority, evidence) = GiftStage(whole, policy, p, Gift(Offer(10, 2, 1)));
        CampaignSelectedGiftPhaseResult Run(CampaignSelectedMerchandiseCampaign s) =>
            CampaignSelectedGiftPhase.Calculate(whole, authority, [s], policy, [evidence], SelectedBudget(), default);
        var preview = Run(source).Preview!;
        Assert.Equal(2900L, preview.Merchandise.RemainingMinor);
        Assert.Empty(Assert.Single(preview.Gifts).PaidSlices);
        Assert.Empty(preview.Gifts[0].GrantSlices);
        Assert.Empty(preview.Aggregate.Demand);
        var claimed = source with { Candidate = source.Candidate with
            { InvariantClaims = [new(evidence.GrantBindings[0].Key, 0, 0, 1)] } };
        Assert.Equal(CampaignSelectedGiftPhaseReason.InvariantClaimsUnproved, Run(claimed).Reason);
    }

    [Fact]
    public void Gift_phase_needs_an_explicit_choice_and_never_substitutes_or_consumes_unselected_grants()
    {
        var p = Purchase(50, 1, 60, 100);
        var whole = SelectedBasis(p);
        var policy = GiftStagePolicy(whole);
        var b = Gift(Offer(10, 2, 1), Offer(11, 3, 1)) with
            { Family = "gift_choice", ReceiptMode = "once", RepeatStep = null, ChooseCount = 1 };
        var (source, authority, evidence) = GiftStage(whole, policy, p, b);
        CampaignSelectedGiftPhaseResult Run(CampaignSelectedGiftOwnerEvidence e) =>
            CampaignSelectedGiftPhase.Calculate(whole, authority, [source], policy, [e], SelectedBudget(), default);
        Assert.Equal(CampaignSelectedGiftPhaseStatus.ChoiceRequired, Run(evidence).Status);
        var request = new CampaignRewardGiftChoiceRequest(source.Terms.CampaignId, source.Terms.RevisionId,
            source.Terms.TermsFingerprint, b.BenefitId, [new(b.GiftItems[1].RowId, source.Terms.Gifts[1].CommitmentId)]);
        var selected = evidence with { Choices = new Dictionary<Guid, CampaignRewardGiftChoiceRequest> { [b.BenefitId] = request } };
        Assert.Equal(evidence.GrantBindings[1].Key, Assert.Single(Assert.Single(Run(selected).Preview!.Gifts).GrantSlices).Key);
        Assert.Null(Run(selected with { GrantBindings = [evidence.GrantBindings[0]] }).Preview);
    }

    [Fact]
    public void Direct_gift_after_set_price_uses_only_the_exact_remaining_native_units()
    {
        var p = Purchase(50, 1, 60, 100);
        var whole = SelectedBasis(p);
        var policy = GiftStagePolicy(whole, residual: true);
        var (gift, authority, evidence) = GiftStage(whole, policy, p, Gift(Offer(10, 2, 1)));
        var offer = p.OfferId!.Value;
        var target = new SetPriceTargetInput(Id(16001), offer, 90, "IRR");
        var binding = CampaignScopedPriceMatrix.RequireExactTargets(true, [new ScopedPriceOfferFact(offer, Seller, 100, "IRR")],
            [target], "IR", "IRR", Seller);
        var benefit = Matrix([target], binding) with { BenefitId = Id(16000),
            Caps = [new(Id(16000), "money", 300)] };
        var id = new CampaignCompositionCandidateId(Id(17000), Id(17001));
        var gateIds = gift.Candidate.RequiredGates;
        var report = CampaignExecutionGatePolicy.Evaluate(new(id.CampaignId, id.RevisionId, 1, whole.Scope,
            policy.Identity, whole.EvaluatedAt), policy, gateIds, gateIds.Select(g => new GiftStageVerifier(g)).ToArray(),
            SelectedBudget(), default);
        var set = new CampaignSelectedMerchandiseCampaign(gift.Candidate with
            { Id = id, BenefitIds = [benefit.BenefitId], Gates = report }, gift.Terms with
            { CampaignId = id.CampaignId, RevisionId = id.RevisionId, Gifts = [],
                Document = gift.Terms.Document with { Benefits = [benefit], FundingPlans = [] } },
            new Dictionary<Guid, CampaignRewardSetPriceMatrixProof> { [benefit.BenefitId] =
                new("IR", "IRR", true, [new(offer, Seller)], []) });
        var result = CampaignSelectedGiftPhase.Calculate(whole, authority, [gift, set], policy, [evidence], SelectedBudget(), default);
        Assert.Equal(CampaignSelectedGiftPhaseStatus.Prepared, result.Status);
        var preview = result.Preview!;
        Assert.Equal(5700L, preview.Merchandise.RemainingMinor);
        Assert.Equal(30L, Assert.Single(Assert.Single(preview.Merchandise.Steps).QuantitySlices).QuantityScaled);
        var giftStep = Assert.Single(preview.Gifts);
        var slice = Assert.Single(giftStep.PaidSlices);
        Assert.Equal(30L, slice.OffsetScaled);
        Assert.Equal(30L, slice.QuantityScaled);
        Assert.Equal(1m, Assert.Single(giftStep.Recalculation.Calculation.Rows).ProposedQuantity);
        Assert.Equal(5L, preview.Aggregate.ProposedCostMinor);
    }
}
