using System.Security.Cryptography;
using System.Text;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignRewardSetPriceUnitMathTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static CampaignRewardFraction Fraction(long numerator, long denominator = 1)
    {
        Assert.True(CampaignRewardFraction.TryCreate(numerator, denominator, out var result));
        return result;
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

    private static CampaignRewardSetPriceStepSelection Select(long price, long special, long available,
        int precision = 0, decimal? step = null, bool bundle = false, CampaignRewardFraction? qty = null,
        long? cap = null, CampaignRewardFraction? prior = null)
    {
        Assert.True(CampaignRewardSetPriceUnitMath.TrySelect(price, special, available, precision, step,
            bundle, qty, prior ?? Fraction(0), cap, out var selected));
        Assert.NotNull(selected);
        Assert.Equal(special, selected!.SpecialUnitMinor);
        Assert.InRange(selected.ConsumedQuantityScaled, 0L, available);
        Assert.True(selected.RawSpecialMinor.TryAdd(selected.RawSavingsMinor, out var total));
        Assert.Equal(selected.RawBaseMinor, total);
        return selected;
    }

    [Fact]
    public void Offer_only_runtime_binding_keeps_original_v1_bytes_and_does_not_reprice()
    {
        var seller = Id(5);
        var offer = new ScopedPriceOfferFact(Id(10), seller, 100, "IRR");
        var target = new SetPriceTargetInput(Id(20), offer.OfferId, 90, "IRR"); // null kind is legacy Offer key
        var binding = CampaignScopedPriceMatrix.RequireExactTargets(true, [offer], [target], "IR", "IRR", seller);
        var original = $"scoped-price-v1|2:IR|IRR|{seller:D}|{offer.OfferId:D}:{seller:D}";
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(original))).ToLowerInvariant(), binding);
        var matrix = Matrix([target], binding);
        ScopedPriceOfferIdentity[] identities = [new(offer.OfferId, seller)];
        Assert.True(CampaignScopedPriceMatrix.VerifyFrozenBinding(matrix, true, identities, [], "IR", "IRR", seller));
        Assert.True(CampaignScopedPriceMatrix.VerifyFrozenBinding(matrix with
        { SetPriceTargets = [target with { TargetKind = "offer" }] }, true, identities, [], "IR", "IRR", seller));
        // Authoring still requires a special price below the actual current base.
        Assert.Throws<ContractOperationException>(() => CampaignScopedPriceMatrix.RequireExactTargets(true,
            [offer with { BasePriceMinor = 80 }], [target], "IR", "IRR", seller));
        // Runtime identity does not change because price fell; native unit math returns zero.
        var noAward = Select(80, 90, 7);
        Assert.Equal("PRICE_NOT_LOWER", noAward.Reason);
        Assert.Equal(0L, noAward.ConsumedQuantityScaled);
        Assert.True(noAward.RawSavingsMinor.IsZero);
        Assert.False(CampaignScopedPriceMatrix.VerifyFrozenBinding(matrix, false, identities, [], "IR", "IRR", seller));
        Assert.False(CampaignScopedPriceMatrix.VerifyFrozenBinding(matrix, true, [], [], "IR", "IRR", seller));
        Assert.False(CampaignScopedPriceMatrix.VerifyFrozenBinding(matrix, true, [new(offer.OfferId, Id(6))],
            [], "IR", "IRR", seller));
        Assert.False(CampaignScopedPriceMatrix.VerifyFrozenBinding(matrix, true, identities, [], "US", "IRR", seller));
        Assert.False(CampaignScopedPriceMatrix.VerifyFrozenBinding(matrix with
        { SetPriceScopeMode = null, SetPriceScopeBinding = null }, true, identities, [], "IR", "IRR", seller));
    }

    [Fact]
    public void Mixed_binding_remains_v2_order_independent_but_rejects_new_target_revision_and_fingerprint()
    {
        var seller = Id(5);
        var offer = new ScopedPriceOfferFact(Id(10), seller, 100, "IRR");
        var bundle = new ScopedPriceBundleFact(new(Id(10), 3), seller, 500, "IRR", Id(40), new string('a', 64));
        SetPriceTargetInput[] targets = [new(Id(20), offer.OfferId, 90, "IRR", "offer"),
            new(Id(21), null, 400, "IRR", "bundle", bundle.Key.BundleId, bundle.Key.BundleRevision)];
        var binding = CampaignScopedPriceMatrix.RequireExactTargets(true, [offer], targets, "IR", "IRR", seller, [bundle]);
        var original = $"scoped-price-v2|2:IR|IRR|{seller:D}|offer:{offer.OfferId:D}:{seller:D}"
            + $"|bundle:{bundle.Key.BundleId:D}:3:{seller:D}:{bundle.CompositionFingerprint}";
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(original))).ToLowerInvariant(), binding);
        var matrix = Matrix(targets, binding);
        ScopedPriceOfferIdentity[] offers = [new(offer.OfferId, seller)];
        var identity = new ScopedPriceBundleIdentity(bundle.Key, seller, bundle.CompositionFingerprint);
        Assert.True(CampaignScopedPriceMatrix.VerifyFrozenBinding(matrix with { SetPriceTargets = targets.Reverse().ToArray() },
            true, offers, [identity], "IR", "IRR", seller));
        Assert.False(CampaignScopedPriceMatrix.VerifyFrozenBinding(matrix, true, [new(Id(99), seller)],
            [identity], "IR", "IRR", seller));
        Assert.False(CampaignScopedPriceMatrix.VerifyFrozenBinding(matrix, true, offers,
            [identity with { Key = identity.Key with { BundleRevision = 4 } }], "IR", "IRR", seller));
        Assert.False(CampaignScopedPriceMatrix.VerifyFrozenBinding(matrix, true, offers,
            [identity with { CompositionFingerprint = new string('b', 64) }], "IR", "IRR", seller));
        Assert.False(CampaignScopedPriceMatrix.VerifyFrozenBinding(matrix, true, offers,
            [identity], "IR", "USD", seller));
        Assert.False(CampaignScopedPriceMatrix.VerifyFrozenBinding(matrix, true, offers,
            [], "IR", "IRR", seller));
    }

    [Fact]
    public void Whole_offer_and_bundle_native_caps_never_change_unit_price()
    {
        var all = Select(100, 80, 15);
        Assert.Equal(15L, all.ConsumedQuantityScaled);
        Assert.Equal(Fraction(300), all.RawSavingsMinor);
        var limited = Select(100, 80, 15, cap: 55);
        Assert.Equal(2L, limited.ConsumedQuantityScaled);
        Assert.Equal(Fraction(40), limited.RawSavingsMinor);
        Assert.True(limited.MoneyCapApplied);
        Assert.Equal(Fraction(160), limited.RawSpecialMinor);
        Assert.Equal(0L, Select(100, 80, 15, cap: 19).ConsumedQuantityScaled);
        Assert.Equal(0L, Select(100, 80, 15, cap: 0).ConsumedQuantityScaled);
        Assert.Equal(0L, Select(80, 80, 15).ConsumedQuantityScaled);
        var bundle = Select(500, 400, 4, bundle: true, cap: 250);
        Assert.Equal(2L, bundle.ConsumedQuantityScaled);
        Assert.Equal(Fraction(200), bundle.RawSavingsMinor);
        Assert.Equal(Fraction(800), bundle.RawSpecialMinor);
    }

    [Fact]
    public void Fractional_steps_use_exact_remaining_quantity_and_strict_final_rounding_boundary()
    {
        // Savings per 0.25 step = 0.75 minor. At cap 1, two steps would be 1.5 → 2.
        var first = Select(10, 7, 100, precision: 2, step: 0.25m, cap: 1);
        Assert.Equal(25L, first.ConsumedQuantityScaled);
        Assert.Equal(Fraction(3, 4), first.RawSavingsMinor);
        var second = Select(10, 7, 100, precision: 2, step: 0.25m, cap: 2);
        Assert.Equal(75L, second.ConsumedQuantityScaled);
        Assert.Equal(Fraction(9, 4), second.RawSavingsMinor);
        Assert.True(CampaignRewardMath.TryRoundAward(second.RawSavingsMinor, out var rounded));
        Assert.Equal(2L, rounded);
        var prior = Select(10, 7, 100, precision: 2, step: 0.25m, cap: 2, prior: Fraction(5, 4));
        Assert.Equal(25L, prior.ConsumedQuantityScaled);
        Assert.Equal(Fraction(3, 4), prior.RawSavingsMinor);
        var quantity = Select(100, 90, 100, precision: 2, step: 0.25m, qty: Fraction(3, 5));
        Assert.Equal(50L, quantity.ConsumedQuantityScaled);
        Assert.True(quantity.QuantityCapApplied);
        Assert.Equal(Fraction(5), quantity.RawSavingsMinor);
    }

    [Fact]
    public void Invalid_context_is_not_a_zero_award_and_large_native_counts_use_a_quotient()
    {
        Assert.False(CampaignRewardSetPriceUnitMath.TrySelect(100, 0, 10, 0, null, false,
            null, Fraction(0), null, out var invalid));
        Assert.Null(invalid);
        Assert.False(CampaignRewardSetPriceUnitMath.TrySelect(100, 90, 100, 2, 0.3m, false,
            null, Fraction(0), null, out _));
        Assert.False(CampaignRewardSetPriceUnitMath.TrySelect(100, 90, 15, 1, null, true,
            null, Fraction(0), null, out _));
        Assert.False(CampaignRewardSetPriceUnitMath.TrySelect(100, 90, 10, 0, null, false,
            null, default, 100, out _));
        Assert.False(CampaignRewardSetPriceUnitMath.TrySelect(100, 90, 10, 0, null, false,
            null, Fraction(21, 2), 10, out _)); // prior exactly 10.5 rounds beyond cap
        var big = Select(100, 99, 1_000_000_000, cap: 5);
        Assert.Equal(5L, big.ConsumedQuantityScaled);
        Assert.Equal(Fraction(5), big.RawSavingsMinor);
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

    private static (BenefitInput Benefit, CampaignRewardSetPriceMatrixProof Proof) ScopedMatrix(
        SetPriceTargetInput[] targets, ScopedPriceOfferIdentity[] offers, ScopedPriceBundleIdentity[]? bundles = null)
    {
        bundles ??= [];
        var binding = CampaignScopedPriceMatrix.RequireIdentityBinding(true, offers, targets, "IR", "IRR", Seller, bundles);
        return (Matrix(targets, binding), new("IR", "IRR", true, offers, bundles));
    }

    private static CampaignRewardSetPriceProposal Scoped(BenefitInput benefit, CampaignRewardSetPriceMatrixProof? proof,
        CampaignRewardPaidMoneyBasis basis, Guid[]? matched = null)
    {
        var proofs = new Dictionary<Guid, CampaignRewardSetPriceMatrixProof>();
        if (proof is not null) proofs.Add(benefit.BenefitId, proof);
        return Assert.Single(CampaignRewardSetPriceScopedPolicy.CalculateIndependent([benefit], basis,
            matched ?? basis.Groups.SelectMany(g => g.Lines).Select(l => l.LineId).ToArray(), Seller, "IR", "IRR", proofs));
    }

    [Fact]
    public void Scoped_does_not_discount_new_dynamic_offer_and_applies_native_cap_in_canonical_order()
    {
        SetPriceTargetInput[] targets = [new(Id(10), Id(1001), 80, "IRR"), new(Id(11), Id(1002), 50, "IRR")];
        var (benefit, proof) = ScopedMatrix(targets, [new(Id(1001), Seller), new(Id(1002), Seller)]);
        benefit = benefit with { Caps = [new(benefit.BenefitId, "money", 75)] };
        var basis = Paid(Purchase(50, 1, 2, 100), Purchase(51, 1, 1, 100),
            Purchase(52, 2, 3, 65), Purchase(53, 3, 10, 1000));
        var proposed = Scoped(benefit, proof, basis);
        Assert.Equal(CampaignRewardGoodsStatus.Calculated, proposed.Status);
        Assert.Contains("GATE-SETPRICE-UNCONVENTIONAL-THRESHOLD", proposed.ExecutionGates);
        Assert.True(proposed.RequiresComposition);
        var result = Assert.IsType<CampaignRewardSetPriceCalculation>(proposed.Calculation);
        Assert.Equal(75L, result.DiscountMinor); // 3*20 + 1*15
        Assert.Equal(0L, result.Lines.Single(l => l.LineId == Id(53)).DiscountMinor);
        Assert.Equal(1L, result.Lines.Single(l => l.LineId == Id(52)).ConsumedQuantityScaled);
        Assert.Equal(result.DiscountMinor, result.Lines.Sum(l => l.DiscountMinor));
        Assert.Equal(result.PostBenefitMinor, result.Lines.Sum(l => l.RemainingMinor));
        Assert.Equal(result.EligibleBaseMinor - result.DiscountMinor, result.PostBenefitMinor);
        var reversed = Scoped(benefit, proof, Paid(Purchase(53, 3, 10, 1000), Purchase(52, 2, 3, 65),
            Purchase(51, 1, 1, 100), Purchase(50, 1, 2, 100))).Calculation!;
        Assert.Equal(result.Lines.ToArray(), reversed.Lines.ToArray());
        Assert.Equal(result.Groups.ToArray(), reversed.Groups.ToArray());
        Assert.Null(Scoped(benefit, proof, basis, [Id(50), Id(51)]).Calculation);
        Assert.Null(Scoped(benefit, null, basis).Calculation);
        Assert.Null(Scoped(benefit, proof with { Complete = false }, basis).Calculation);
    }

    [Fact]
    public void Scoped_fractional_native_price_never_redistributes_a_floor_to_extras()
    {
        var (benefit, proof) = ScopedMatrix([new(Id(10), Id(1001), 7, "IRR")], [new(Id(1001), Seller)]);
        benefit = benefit with { Caps = [new(benefit.BenefitId, "money", 2)] };
        var split = Scoped(benefit, proof, Paid(Purchase(50, 1, 0.5m, 10, 2, 0.25m),
            Purchase(51, 1, 0.5m, 10, 2, 0.25m)));
        var merged = Scoped(benefit, proof, Paid(Purchase(52, 1, 1m, 10, 2, 0.25m)));
        // Rounded base 8 and promised price 5 require 3, not the independently rounded 2.
        Assert.Equal(CampaignRewardGoodsStatus.Blocked, split.Status);
        Assert.Equal(split.Reason, merged.Reason);
        Assert.Null(split.Calculation);
        Assert.Null(merged.Calculation);

        var (validBenefit, validProof) = ScopedMatrix([new(Id(10), Id(1001), 8, "IRR")], [new(Id(1001), Seller)]);
        validBenefit = validBenefit with { Caps = [new(validBenefit.BenefitId, "quantity", null, 0.75m, 2)] };
        var valid = Scoped(validBenefit, validProof, Paid(Purchase(50, 1, 0.5m, 10, 2, 0.25m),
            Purchase(51, 1, 0.5m, 10, 2, 0.25m))).Calculation!;
        Assert.Equal(2L, valid.DiscountMinor);
        Assert.Equal(75L, valid.Lines.Sum(l => l.ConsumedQuantityScaled));
        Assert.Equal(valid.DiscountMinor, Scoped(validBenefit, validProof,
            Paid(Purchase(52, 1, 1m, 10, 2, 0.25m))).Calculation!.DiscountMinor);

        var (pennyBenefit, pennyProof) = ScopedMatrix([new(Id(10), Id(1001), 1, "IRR")], [new(Id(1001), Seller)]);
        var penny = Scoped(pennyBenefit, pennyProof, Paid(Purchase(50, 1, 0.6m, 2, 1, 0.1m)));
        Assert.Equal(CampaignRewardGoodsStatus.Blocked, penny.Status);
        Assert.Null(penny.Calculation);

        // Actual owner base rounding can make the native protected award impossible.
        // Two groups each raw 0.4 savings, but zero actual rounded paid capacity: never shift to a third line.
        var (tiny, tinyProof) = ScopedMatrix([new(Id(20), Id(1001), 1, "IRR"),
            new(Id(21), Id(1002), 1, "IRR")], [new(Id(1001), Seller), new(Id(1002), Seller)]);
        var tinyBasis = Paid(Purchase(50, 1, 0.04m, 11, 2), Purchase(51, 2, 0.04m, 11, 2), Purchase(52, 3, 1, 500));
        var blocked = Scoped(tiny, tinyProof, tinyBasis);
        Assert.Equal("SETPRICE_ALLOCATION_CAPACITY_UNPROVED", blocked.Reason);
        Assert.Null(blocked.Calculation);
    }

    [Fact]
    public void Zero_rounded_set_price_returns_no_consumption_but_keeps_requested_raw()
    {
        var (benefit, proof) = ScopedMatrix([new(Id(10), Id(1001), 1, "IRR")], [new(Id(1001), Seller)]);
        var result = Scoped(benefit, proof, Paid(Purchase(50, 1, 0.1m, 2, 1, 0.1m)));
        Assert.Equal(CampaignRewardGoodsStatus.NoAward, result.Status);
        var calculation = result.Calculation!;
        Assert.Equal(Fraction(1, 10), calculation.RequestedRawSavingsMinor!.Value);
        Assert.True(calculation.RawSavingsMinor.IsZero);
        Assert.Equal(0L, Assert.Single(calculation.Groups).Selection.ConsumedQuantityScaled);
        Assert.Equal(0L, Assert.Single(calculation.Lines).ConsumedQuantityScaled);
        Assert.Equal(Id(50), Assert.Single(calculation.Lines).LineId);
    }

    [Fact]
    public void Scoped_rejects_different_paid_qualifiers_and_incompatible_quantity_cap_units()
    {
        var (benefit, proof) = ScopedMatrix([new(Id(10), Id(1001), 80, "IRR"),
            new(Id(11), Id(1002), 50, "IRR")], [new(Id(1001), Seller), new(Id(1002), Seller)]);
        var differentPrice = Scoped(benefit, proof, Paid(Purchase(50, 1, 1, 100),
            Purchase(51, 1, 1, 110, priceKey: 99)));
        Assert.Equal("SETPRICE_PRICE_CONTEXT_UNPROVED", differentPrice.Reason);
        Assert.Null(differentPrice.Calculation);
        var quantityBenefit = benefit with { Caps = [new(benefit.BenefitId, "quantity", null, 1.25m, 2)] };
        var incompatible = Scoped(quantityBenefit, proof, Paid(Purchase(50, 1, 1, 100),
            Purchase(51, 2, 1, 100, unit: Id(702))));
        Assert.Equal("SETPRICE_QUANTITY_CONTEXT_UNPROVED", incompatible.Reason);
        Assert.Null(incompatible.Calculation);
        var (exactBenefit, exactProof) = ScopedMatrix([new(Id(10), Id(1001), 80, "IRR"),
            new(Id(11), Id(1002), 60, "IRR")], [new(Id(1001), Seller), new(Id(1002), Seller)]);
        var valid = Scoped(exactBenefit with { Caps = quantityBenefit.Caps }, exactProof,
            Paid(Purchase(50, 1, 1, 100, 2, 0.25m), Purchase(51, 2, 1, 100, 2, 0.25m)));
        Assert.Contains("GATE-SETPRICE-QUANTITY-SCOPE-PROOF", valid.ExecutionGates);
        Assert.Equal(125L, valid.Calculation!.Lines.Sum(l => l.ConsumedQuantityScaled));
    }

    [Fact]
    public void Scoped_whole_bundle_uses_only_its_authored_paid_price_and_exact_composition()
    {
        string fingerprint = new('a', 64);
        var key = new ScopedBundleKey(Id(5001), 1);
        var (benefit, proof) = ScopedMatrix(
            [new(Id(10), null, 400, "IRR", "bundle", key.BundleId, key.BundleRevision)],
            [], [new(key, Seller, fingerprint)]);
        benefit = benefit with { Caps = [new(benefit.BenefitId, "money", 250)] };
        var result = Scoped(benefit, proof, Paid(BundlePurchase(50, 1, 1, 4, 500, fingerprint),
            Purchase(51, 1, 20, 100))).Calculation!;
        Assert.Equal(200L, result.DiscountMinor);
        Assert.Equal(2L, result.Lines.Single(l => l.LineId == Id(50)).ConsumedQuantityScaled);
        Assert.Equal(0L, result.Lines.Single(l => l.LineId == Id(51)).DiscountMinor);
        Assert.Equal(Fraction(800), Assert.Single(result.Groups).Selection.RawSpecialMinor);
        var wrong = Scoped(benefit, proof, Paid(BundlePurchase(50, 1, 1, 4, 500, new string('b', 64))));
        Assert.Equal("SETPRICE_BUNDLE_PAID_PROOF_UNPROVED", wrong.Reason);
        Assert.Null(wrong.Calculation);
    }

    [Fact]
    public void Owner_proof_projection_uses_all_and_only_frozen_keys_and_final_fence_rejects_stale_lines()
    {
        var key = new ScopedBundleKey(Id(5001), 1);
        var bundle = new ScopedPriceBundleIdentity(key, Seller, new string('a', 64));
        var (benefit, expected) = ScopedMatrix([new(Id(10), Id(1001), 80, "IRR"),
            new(Id(11), null, 400, "IRR", "bundle", key.BundleId, key.BundleRevision)],
            [new(Id(1001), Seller)], [bundle]);
        var offers = new Dictionary<Guid, ScopedPriceOfferIdentity>
        {
            [Id(1001)] = new(Id(1001), Seller),
            [Id(9999)] = new(Id(9999), Seller) // non-frozen live/catalog identity must not enter proof
        };
        var bundles = new Dictionary<ScopedBundleKey, ScopedPriceBundleIdentity> { [key] = bundle };
        var proof = CampaignRewardSetPriceProofReader.BuildProof(benefit, "IR", "IRR", offers, bundles);
        Assert.True(proof.Complete);
        Assert.Equal(expected.Offers.ToArray(), proof.Offers.ToArray());
        Assert.Equal(expected.Bundles.ToArray(), proof.Bundles.ToArray());
        var incomplete = CampaignRewardSetPriceProofReader.BuildProof(benefit, "IR", "IRR", offers,
            new Dictionary<ScopedBundleKey, ScopedPriceBundleIdentity>());
        Assert.False(incomplete.Complete);
        var proposed = Scoped(benefit, proof, Paid(Purchase(50, 1, 1, 100),
            BundlePurchase(51, 1, 1, 1, 500, bundle.CompositionFingerprint)));
        var decision = new CampaignCartEligibilityDecision("IRR", Id(800), Id(801), 1, Id(802), Id(803),
            1, "fingerprint", true, "ELIGIBLE", [Id(50), Id(51)], [], [], []);
        Assert.True(CampaignRewardBatchReader.ProposalsMatch(decision, 0, [], [], [proposed]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision with { LineIds = [Id(50), Id(52)] },
            0, [], [], [proposed]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision with { Currency = "USD" },
            0, [], [], [proposed]));
        Assert.False(CampaignRewardBatchReader.ProposalsMatch(decision, 2, [], [], [proposed]));
    }
}
