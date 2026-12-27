using System.Security.Cryptography;
using System.Text;
using Tooba.BuildingBlocks;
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
}
