using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignRewardEconomicBundlePolicyTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static CampaignRewardFraction Fraction(long numerator, long denominator = 1)
    {
        Assert.True(CampaignRewardFraction.TryCreate(numerator, denominator, out var result));
        return result;
    }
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

    private static EligibilityPurchase BundlePurchase(int line, int bundle, long revision, decimal quantity,
        decimal price, string fingerprint)
    {
        var key = new ScopedBundleKey(Id(5000 + bundle), revision);
        var priceId = Id(6000 + bundle);
        var part = new CampaignRewardOfferFact(Id(8000 + bundle), Id(9000 + bundle), Seller, true, false, null);
        return EligibilityPurchase.ForBundle(Id(line), Seller, key, quantity, price, quantity * price,
            null, priceId, fingerprint, 0) with
        {
            RewardFacts = new(Id(line), null, null, [new(part.OfferId, 1, part)],
                new(priceId, "BundleBase", null, At, null, "IRR", 0, null, true))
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


    private static BenefitInput Terms(long price = 180_000, bool repeat = true) =>
        Matrix([], "") with { SetPriceVariant = "bundle", BundleId = Id(5001), BundleRevision = 1,
            BundleCompositionMode = "fixed_all_of", BundlePriceMinor = price, ReceiptMode = repeat ? "repeating" : "once",
            SetPriceScopeMode = null, SetPriceScopeBinding = null };

    private static CampaignRewardEconomicBundleComponent Component(int offer, decimal units, decimal stock,
        int precision = 0, decimal? step = null) =>
        new(Id(1000 + offer), Id(2000 + offer), Seller, units,
            new(Unit, precision, step, QuantityRoundingMode.Nearest), stock);

    private static long QuantityFactor(int precision)
    {
        Assert.True(CampaignRewardMath.TryQuantityFactor(precision, out var factor));
        return factor;
    }

    private static CampaignRewardEconomicBundleProof Proof(CampaignRewardPaidMoneyBasis paid,
        params CampaignRewardEconomicBundleComponent[] components)
    {
        var demand = components.ToDictionary(c => c.OfferId, c => paid.Groups
            .Where(g => g.Key.OfferId == c.OfferId)
            .Sum(g => (decimal)g.ScaledQuantity / QuantityFactor(g.Key.QuantityPrecision)));
        return new(new(Id(5001), 1), Seller, "IR", "IRR", new string('a', 64), true,
            (long)components.Min(c => decimal.Floor(c.AvailableQuantity / c.RequiredQuantity)), components, demand);
    }

    private static CampaignRewardEconomicBundleProposal Calculate(BenefitInput b, CampaignRewardPaidMoneyBasis paid,
        CampaignRewardEconomicBundleProof? proof, Guid[]? matched = null)
    {
        var proofs = new Dictionary<Guid, CampaignRewardEconomicBundleProof>();
        if (proof is not null) proofs.Add(b.BenefitId, proof);
        return Assert.Single(CampaignRewardEconomicBundlePolicy.CalculateIndependent([b], paid,
            matched ?? paid.Groups.SelectMany(g => g.Lines).Select(l => l.LineId).ToArray(), Seller, "IR", "IRR", proofs));
    }

    [Fact]
    public void Exact_complete_pack_price_caps_and_extras()
    {
        var paid = Paid(Purchase(50, 1, 6, 100_000), Purchase(51, 2, 7, 50_000),
            Purchase(52, 3, 4, 80_000), Purchase(53, 4, 9, 99_000));
        var proof = Proof(paid, Component(1, 1, 100), Component(2, 2, 60), Component(3, 1, 80));
        var b = Terms();
        var proposal = Calculate(b, paid, proof);
        Assert.Equal(CampaignRewardGoodsStatus.Calculated, proposal.Status);
        Assert.Contains("GATE-BUNDLE-CATALOG-CONTRACT", proposal.ExecutionGates);
        Assert.True(proposal.RequiresComposition);
        var c = Assert.IsType<CampaignRewardEconomicBundleCalculation>(proposal.Calculation);
        Assert.Equal(3L, c.AvailableCompleteUnits);
        Assert.Equal(30L, c.StockCompleteUnits);
        Assert.Equal(3L, c.SelectedCompleteUnits);
        Assert.Equal(540_000L, c.SpecialTotalMinor);
        Assert.Equal(300_000L, c.DiscountMinor);
        Assert.Equal(Fraction(840_000), c.RawConsumedBaseMinor);
        Assert.Equal(new long[] { 3, 6, 3, 0 }, c.Lines.Select(l => l.ConsumedQuantityScaled).ToArray());
        Assert.Equal(0L, c.Lines.Single(l => l.LineId == Id(53)).DiscountMinor);
        Assert.Equal(c.DiscountMinor, c.Components.Sum(l => l.DiscountMinor));
        Assert.Equal(c.DiscountMinor, c.Lines.Sum(l => l.DiscountMinor));
        var cap = Calculate(b with { Caps = [new(b.BenefitId, "money", 199_999)] }, paid, proof).Calculation!;
        Assert.Equal(1L, cap.SelectedCompleteUnits);
        Assert.Equal(100_000L, cap.DiscountMinor);
        Assert.Equal(180_000L, cap.SpecialTotalMinor);
        Assert.Equal(0L, Calculate(b with { Caps = [new(b.BenefitId, "money", 99_999)] }, paid, proof)
            .Calculation!.SelectedCompleteUnits);
        Assert.Equal(0L, Calculate(b with { Caps = [new(b.BenefitId, "count", 0)] }, paid, proof)
            .Calculation!.SelectedCompleteUnits);
        Assert.Equal(1L, Calculate(b with { Caps = [new(b.BenefitId, "count", 1)] }, paid, proof)
            .Calculation!.SelectedCompleteUnits);
        Assert.Equal(2L, Calculate(b with { RepeatCap = 2 }, paid, proof).Calculation!.SelectedCompleteUnits);
        Assert.Equal(1L, Calculate(Terms(repeat: false), paid, proof).Calculation!.SelectedCompleteUnits);
        Assert.Equal("PRICE_NOT_LOWER", Calculate(Terms(280_001), paid, proof).Reason);
    }

    [Fact]
    public void Paid_parent_bundle_cannot_satisfy_a_missing_component()
    {
        var paid = Paid(Purchase(50, 1, 2, 100_000), Purchase(51, 3, 2, 80_000),
            BundlePurchase(52, 1, 1, 5, 230_000, new string('a', 64)));
        var proof = Proof(paid, Component(1, 1, 100), Component(2, 1, 100), Component(3, 1, 100));
        var noAward = Calculate(Terms(), paid, proof);
        Assert.Equal(CampaignRewardGoodsStatus.NoAward, noAward.Status);
        Assert.Equal("BUNDLE_INCOMPLETE", noAward.Reason);
        Assert.All(noAward.Calculation!.Lines, l => Assert.Equal(0L, l.DiscountMinor));
    }

    [Fact]
    public void Proof_failures_never_generate_a_monetary_calculation()
    {
        var paid = Paid(Purchase(50, 1, 2, 100_000), Purchase(51, 2, 2, 50_000),
            Purchase(52, 3, 2, 80_000));
        var proof = Proof(paid, Component(1, 1, 100), Component(2, 1, 100), Component(3, 1, 100));
        var b = Terms();
        Assert.Equal(50_000L, Calculate(Terms(repeat: false), paid, proof).Calculation!.DiscountMinor);
        foreach (var invalid in new CampaignRewardEconomicBundleProof?[]
        {
            null, proof with { Complete = false }, proof with { Key = new(Id(5001), 2) },
            proof with { SellerId = Id(999) }, proof with { Currency = "USD" },
            proof with { FullPaidOfferDemand = null }, proof with { MaximumCompleteBundleUnits = 99 },
            proof with { Components = [proof.Components[0], proof.Components[0]] },
            proof with { FullPaidOfferDemand = new Dictionary<Guid, decimal>
                { [Id(1001)] = 101, [Id(1002)] = 2, [Id(1003)] = 2 } }
        })
        {
            var result = Calculate(b, paid, invalid);
            Assert.Equal(CampaignRewardGoodsStatus.Blocked, result.Status);
            Assert.Null(result.Calculation);
        }
        Assert.Null(Calculate(b, paid, proof, [Id(50), Id(52)]).Calculation);
        Assert.Equal("BUNDLE_COMPOSITION_GATED", Calculate(b with
            { BundleCompositionMode = "choose_n", ChooseNCount = 2 }, paid, proof).Reason);
        var alternate = Paid(Purchase(50, 1, 2, 100_000), Purchase(51, 2, 2, 50_000),
            Purchase(52, 3, 2, 80_000), Purchase(53, 1, 1, 200_000, priceKey: 99));
        Assert.Equal("BUNDLE_PRICE_CONTEXT_UNPROVED", Calculate(b, alternate,
            Proof(alternate, proof.Components.ToArray())).Reason);
    }

    [Fact]
    public void Fractional_steps_split_merge_and_huge_counts_no_expansion()
    {
        var a = Paid(Purchase(50, 1, 1m, 100, 2, 0.25m), Purchase(51, 2, 2, 30));
        var b = Paid(Purchase(53, 1, 0.75m, 100, 2, 0.25m), Purchase(50, 1, 0.25m, 100, 2, 0.25m),
            Purchase(51, 2, 2, 30));
        var parts = new[] { Component(1, 0.5m, 10, 2, 0.25m), Component(2, 1, 100) };
        var x = Calculate(Terms(70), a, Proof(a, parts)).Calculation!;
        var y = Calculate(Terms(70), b, Proof(b, parts.Reverse().ToArray())).Calculation!;
        Assert.Equal(2L, x.SelectedCompleteUnits);
        Assert.Equal(20L, x.DiscountMinor);
        Assert.Equal(x.DiscountMinor, y.DiscountMinor);
        Assert.Equal(x.SpecialTotalMinor, y.SpecialTotalMinor);
        var wrongStep = Proof(a, Component(1, 0.3m, 10, 2, 0.25m), parts[1]);
        Assert.Null(Calculate(Terms(70), a, wrongStep).Calculation);
        var large = Paid(Purchase(50, 1, 1_000_000, 100), Purchase(51, 2, 2_000_000, 30));
        var result = Calculate(Terms(150), large,
            Proof(large, Component(1, 1, 1_000_000), Component(2, 2, 2_000_000))).Calculation!;
        Assert.Equal(1_000_000L, result.SelectedCompleteUnits);
        Assert.Equal(10_000_000L, result.DiscountMinor);
    }

    [Fact]
    public void Owner_proof_requires_same_explicit_fulfillment_physical_facts_and_complete_paid_demand()
    {
        var target = new BundleSaleProofTarget(new(Id(5001), 1), Seller);
        var channel = SalesChannel.Marketplace;
        var definition = new BundleDefinitionReference(target.Key.BundleId, target.Key.BundleRevision,
            BundleCompositionMode.FixedAllOf, Seller, "IRR", new string('a', 64),
            [new(Id(1001), 1, Seller), new(Id(1002), 2, Seller)], true);
        BundleSaleComponentProof ComponentFact(int n) => new(Id(1000 + n),
            new(Id(1000 + n), Id(2000 + n), Seller, channel, OfferStatus.Active, null,
                FulfillmentResponsibility: OfferFulfillmentResponsibility.Seller, FulfillmentShippingTypeId: Id(999)),
            new(Id(1000 + n), true, true, false, false), 10m);
        var owner = new BundleSaleProof(definition, new(target.Key, true, true, 5m, definition.CompositionFingerprint),
            [ComponentFact(1), ComponentFact(2)]);
        Assert.True(CampaignRewardEconomicBundleProofReader.ValidOwnerProof(target, owner, "IRR", channel));
        Assert.False(CampaignRewardEconomicBundleProofReader.ValidOwnerProof(target, owner with
        {
            Components = [owner.Components[0], owner.Components[1] with
            { Identity = owner.Components[1].Identity! with { FulfillmentShippingTypeId = Id(998) } }]
        }, "IRR", channel));
        Assert.False(CampaignRewardEconomicBundleProofReader.ValidOwnerProof(target, owner with
        { Definition = definition with { BundleRevision = 2 } }, "IRR", channel));
        var q = new CampaignRewardQuantityFact(Unit, 0, null, QuantityRoundingMode.Nearest);
        var quantities = new Dictionary<Guid, CampaignRewardQuantityFact> { [Id(2001)] = q, [Id(2002)] = q };
        var physical = new Dictionary<Guid, CatalogPhysicalSpecificationFacts>
        { [Id(2001)] = new(100, null, null, null), [Id(2002)] = new(200, null, null, null) };
        var supply = new RewardSupplyRead(new Dictionary<Guid, IReadOnlyList<CampaignRewardGiftSupply>>(),
            new Dictionary<Guid, decimal> { [Id(1001)] = 2, [Id(9999)] = 1 });
        var proof = CampaignRewardEconomicBundleProofReader.BuildProof(owner, "IR", "IRR",
            QuantityRoundingMode.Nearest, quantities, physical, supply);
        Assert.NotNull(proof);
        Assert.Equal(2m, proof!.FullPaidOfferDemand![Id(1001)]);
        Assert.Equal(0m, proof.FullPaidOfferDemand[Id(1002)]);
        Assert.False(proof.FullPaidOfferDemand.ContainsKey(Id(9999)));
        Assert.Null(CampaignRewardEconomicBundleProofReader.BuildProof(owner, "IR", "IRR",
            QuantityRoundingMode.Nearest, quantities, physical, supply with { PaidDemand = null }));
        physical.Remove(Id(2002));
        Assert.Null(CampaignRewardEconomicBundleProofReader.BuildProof(owner, "IR", "IRR",
            QuantityRoundingMode.Nearest, quantities, physical, supply));
    }

    [Fact]
    public void Independent_overlap_is_gated_and_final_fence_drops_stale_line_or_money_context()
    {
        var paid = Paid(Purchase(50, 1, 2, 100_000), Purchase(51, 2, 2, 50_000),
            Purchase(52, 3, 2, 80_000));
        var proof = Proof(paid, Component(1, 1, 100), Component(2, 1, 100), Component(3, 1, 100));
        var one = Terms(repeat: false);
        var two = Terms(repeat: false) with { BenefitId = Id(2) };
        var proposed = CampaignRewardEconomicBundlePolicy.CalculateIndependent([two, one], paid,
            [Id(50), Id(51), Id(52)], Seller, "IR", "IRR",
            new Dictionary<Guid, CampaignRewardEconomicBundleProof> { [one.BenefitId] = proof, [two.BenefitId] = proof });
        Assert.Equal(2, proposed.Count);
        Assert.All(proposed, p =>
        {
            Assert.Equal(50_000L, p.Calculation!.DiscountMinor);
            Assert.Contains("GATE-COMPOSITION-CONFLICT", p.ExecutionGates);
            Assert.True(p.RequiresComposition);
        });
        var decision = new CampaignCartEligibilityDecision("IRR", Id(800), Id(801), 1, Id(802), Id(803),
            1, "fingerprint", true, "ELIGIBLE", [Id(50), Id(51), Id(52)], [], [], []);
        Assert.True(CampaignRewardBatchReader.ProposalsMatch(decision, 0, [], [], [], proposed));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision with { LineIds = [Id(50), Id(51), Id(53)] },
            0, [], [], [], proposed));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision with { Currency = "USD" },
            0, [], [], [], proposed));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision, 2, [], [], [], proposed));
    }
}
