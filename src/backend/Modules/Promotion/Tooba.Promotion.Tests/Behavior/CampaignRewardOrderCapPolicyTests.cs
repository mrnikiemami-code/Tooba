using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignRewardOrderCapPolicyTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly string Fingerprint = new('a', 64);
    private static readonly string PlanFingerprint = new('b', 64);

    private static BenefitInput Benefit(int id, string family) =>
        new(BenefitId: Id(id), Form: "single", Family: family, TierBasis: null, TierMode: null,
            QuantityPrecision: null, ReceiptMode: "once", RepeatStep: null, RepeatCap: null,
            PercentageBps: null, AmountMinor: null, FixedMode: null, SetPriceVariant: null,
            BundleId: null, BundleRevision: null, BundleCompositionMode: null, ChooseNCount: null,
            BundlePriceMinor: null, ChooseCount: null, ShippingDiscountKind: null, ShippingMethodScope: null,
            ShippingPercentageBps: null, ShippingAmountMinor: null, CreditVersion: null, CreditKind: null,
            CreditPercentageBps: null, CreditAmountMinor: null, CreditExpiryKind: null, CreditExpiryDays: null,
            LoyaltyVersion: null, LoyaltyAwardMode: null, LoyaltyFixedPoints: null, LoyaltyIncrementMinor: null,
            LoyaltyPointsPerIncrement: null, GiftItems: [], SetPriceTargets: [], CombinationItems: [],
            ShippingMethods: [], Tiers: [], Caps: []);

    private static BenefitInput Percent => Benefit(1, "percentage_off") with { PercentageBps = 5000 };
    private static BenefitInput Credit => Benefit(2, "cashback") with { CreditVersion = 2, CreditKind = "percentage",
        CreditPercentageBps = 1000, CreditExpiryKind = "never" };
    private static BenefitInput Fixed => Benefit(3, "fixed_amount_off") with { AmountMinor = 80, FixedMode = "total" };
    private static BenefitInput Ship => Benefit(4, "shipping_discount") with { ShippingDiscountKind = "percentage",
        ShippingPercentageBps = 5000, ShippingMethodScope = "all_authorized" };

    private static CampaignRewardScopeStamp Stamp => new(Id(900), 2, Id(901), Id(902), Fingerprint, "IRR", 0, [Id(100)]);

    private static LimitsInput Limits(long? order = null) => new("unlimited", null, null, null, null, order, "automatic", null, []);

    private static CampaignRewardSnapshotTerms Terms(LimitsInput? limits, params BenefitInput[] benefits) =>
        new(1, 1, Id(901), Id(902), Id(700), Fingerprint, Id(903), Id(904), 1, 0,
            new("IRR", null, benefits, [], limits), false, []);

    private static CampaignRewardOrderCapDemand Demand(int benefit, CampaignRewardCostDimension dim, long amount) =>
        new(Id(benefit), dim, amount);

    private static CampaignRewardOrderCapSelection Select(CampaignRewardOrderCapPolicyKind policy,
        params CampaignRewardOrderCapDemand[] rows) =>
        new(Stamp, Id(905), PlanFingerprint, policy, rows);

    [Fact]
    public void Authored_budget_and_funder_caps_distinguish_zero_unlimited_missing_and_seller_exception()
    {
        var l = Limits(0) with { BudgetMode = "limited", BudgetCapMinor = 0, MaxCampaignOrders = 0,
            MaxUsesPerCustomer = 0, PerCustomerPeriod = "campaign",
            FunderLimits = [new(Id(10), "seller", null, 100), new(Id(11), "seller", Id(701), null),
                new(Id(12), "seller", Id(702), 0), new(Id(13), "partner", Id(703), 50)] };
        Assert.True(CampaignRewardLimitPolicy.TryRead(l, out var metadata));
        Assert.Equal(0L, metadata!.BudgetCapMinor);
        Assert.Equal(0L, metadata.MaxMonetaryPerOrderMinor);
        Assert.Equal(0, metadata.MaxCampaignOrders);
        Assert.True(CampaignRewardLimitPolicy.TryResolveFunder(metadata, "seller", Id(701), out var unlimited));
        Assert.Equal(Id(11), unlimited!.LimitId);
        Assert.Null(unlimited.CapMinor);
        Assert.True(CampaignRewardLimitPolicy.TryResolveFunder(metadata, "seller", Id(702), out var zero));
        Assert.Equal(0L, zero!.CapMinor);
        foreach (var seller in new[] { Id(704), Id(705) })
        {
            Assert.True(CampaignRewardLimitPolicy.TryResolveFunder(metadata, "seller", seller, out var wildcard));
            Assert.Equal(Id(10), wildcard!.LimitId);
            Assert.Equal(100L, wildcard.CapMinor);
        }
        Assert.True(CampaignRewardLimitPolicy.TryResolveFunder(metadata, "platform", null, out var noRow));
        Assert.Null(noRow!.LimitId);
        Assert.Null(noRow.CapMinor);
        Assert.False(CampaignRewardLimitPolicy.TryResolveFunder(metadata, "seller", null, out _));
        Assert.False(CampaignRewardLimitPolicy.TryRead(null, out _));
        Assert.False(CampaignRewardLimitPolicy.TryRead(l with { BudgetCapMinor = null }, out _));
        Assert.False(CampaignRewardLimitPolicy.TryRead(l with { BudgetMode = "unlimited" }, out _));
        Assert.False(CampaignRewardLimitPolicy.TryRead(l with { FunderLimits = [new(Id(10), "seller", null, 100),
            new(Id(20), "seller", null, 100)] }, out _));
        Assert.False(CampaignRewardLimitPolicy.TryRead(l with { FunderLimits = [new(Id(10), "partner", null, 100)] }, out _));
        Assert.False(CampaignRewardLimitPolicy.TryRead(l with { PerCustomerPeriod = null }, out _));
        Assert.True(CampaignRewardLimitPolicy.TryRead(Limits(), out var unbounded));
        Assert.Null(unbounded!.BudgetCapMinor);
        Assert.Null(unbounded.MaxMonetaryPerOrderMinor);
    }

    [Fact]
    public void Order_cap_is_applied_once_only_to_selected_goods_shipping_credit_and_never_chooses_priority()
    {
        var terms = Terms(Limits(100), Percent, Ship, Credit);
        var rows = new[]
        {
            Demand(1, CampaignRewardCostDimension.Merchandise, 60),
            Demand(4, CampaignRewardCostDimension.Shipping, 30),
            Demand(2, CampaignRewardCostDimension.DeferredCredit, 30)
        };
        var pending = CampaignRewardOrderCapPolicy.ApplyOrderCap(terms, Stamp, null);
        Assert.Equal(CampaignRewardOrderCapStatus.RequiresComposition, pending.Status);
        Assert.Null(pending.RequestedMinor);
        var unproved = CampaignRewardOrderCapPolicy.ApplyOrderCap(terms, Stamp,
            Select(CampaignRewardOrderCapPolicyKind.Unproved, rows));
        Assert.Equal(CampaignRewardOrderCapStatus.RequiresComposition, unproved.Status);
        Assert.Empty(unproved.Allowances);
        var result = CampaignRewardOrderCapPolicy.ApplyOrderCap(terms, Stamp,
            Select(CampaignRewardOrderCapPolicyKind.AuthorizedSelectedOrder, rows));
        Assert.Equal(CampaignRewardOrderCapStatus.RequiresRecalculation, result.Status);
        Assert.Equal(120L, result.RequestedMinor);
        Assert.Equal(new long[] { 60, 30, 10 }, result.Allowances.Select(a => a.CeilingMinor).ToArray());
        Assert.Equal(100L, result.Allowances.Sum(a => a.CeilingMinor));
        Assert.Equal(CampaignRewardOrderCapStatus.WithinCap,
            CampaignRewardOrderCapPolicy.ApplyOrderCap(Terms(Limits(), Percent, Ship, Credit),
                Stamp, Select(CampaignRewardOrderCapPolicyKind.Unproved, rows)).Status);
        var zero = CampaignRewardOrderCapPolicy.ApplyOrderCap(Terms(Limits(0), Percent, Ship, Credit),
            Stamp, Select(CampaignRewardOrderCapPolicyKind.AuthorizedSelectedOrder, rows));
        Assert.Equal(0L, zero.Allowances.Sum(a => a.CeilingMinor));
    }

    [Fact]
    public void Protected_fixed_and_special_price_application_cannot_be_fragmented_or_silently_dropped()
    {
        var set = Benefit(5, "set_price") with { SetPriceVariant = "unit" };
        var terms = Terms(Limits(100), Percent, Fixed, set);
        var result = CampaignRewardOrderCapPolicy.ApplyOrderCap(terms, Stamp,
            Select(CampaignRewardOrderCapPolicyKind.AuthorizedSelectedOrder,
                Demand(1, CampaignRewardCostDimension.Merchandise, 30),
                Demand(3, CampaignRewardCostDimension.Merchandise, 80)));
        Assert.Equal(CampaignRewardOrderCapStatus.RequiresComposition, result.Status);
        Assert.Empty(result.Allowances);
        var protectedFirst = CampaignRewardOrderCapPolicy.ApplyOrderCap(terms, Stamp,
            Select(CampaignRewardOrderCapPolicyKind.AuthorizedSelectedOrder,
                Demand(3, CampaignRewardCostDimension.Merchandise, 80),
                Demand(1, CampaignRewardCostDimension.Merchandise, 30)));
        Assert.Equal(CampaignRewardOrderCapStatus.RequiresRecalculation, protectedFirst.Status);
        Assert.Equal(new long[] { 80, 20 }, protectedFirst.Allowances.Select(a => a.CeilingMinor).ToArray());
        Assert.Equal(CampaignRewardOrderCapStatus.RequiresComposition,
            CampaignRewardOrderCapPolicy.ApplyOrderCap(terms, Stamp, Select(CampaignRewardOrderCapPolicyKind.AuthorizedSelectedOrder,
                Demand(5, CampaignRewardCostDimension.Merchandise, 101))).Status);
    }

    [Fact]
    public void Wrong_scope_duplicate_benefit_gift_points_or_overflow_cannot_enter_selected_couponless_cap()
    {
        var terms = Terms(Limits(100), Percent, Credit);
        var selected = Select(CampaignRewardOrderCapPolicyKind.AuthorizedSelectedOrder,
            Demand(1, CampaignRewardCostDimension.Merchandise, 60));
        foreach (var bad in new[]
        {
            selected with { Scope = Stamp with { CartVersion = 1 } },
            selected with { Scope = Stamp with { TermsFingerprint = PlanFingerprint } },
            selected with { OrderedDemands = [Demand(1, CampaignRewardCostDimension.Merchandise, 60),
                Demand(1, CampaignRewardCostDimension.Merchandise, 60)] },
            selected with { OrderedDemands = [Demand(1, CampaignRewardCostDimension.GiftCost, 60)] },
            selected with { OrderedDemands = [Demand(1, CampaignRewardCostDimension.LoyaltyPoints, 60)] },
            selected with { OrderedDemands = [Demand(2, CampaignRewardCostDimension.Merchandise, 60)] },
            selected with { OrderedDemands = [Demand(1, CampaignRewardCostDimension.Merchandise, -1)] },
            selected with { OrderedDemands = [Demand(1, CampaignRewardCostDimension.Merchandise, CampaignRewardMath.MaximumMinor),
                Demand(2, CampaignRewardCostDimension.DeferredCredit, 1)] }
        })
        {
            var result = CampaignRewardOrderCapPolicy.ApplyOrderCap(terms, Stamp, bad);
            Assert.Equal(CampaignRewardOrderCapStatus.Invalid, result.Status);
            Assert.Empty(result.Allowances);
        }
    }
}
