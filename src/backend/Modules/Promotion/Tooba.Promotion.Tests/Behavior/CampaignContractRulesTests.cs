using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

/// <summary>
/// Frozen S11 contract rules: lifecycle matrix, largest-remainder share apportionment, authorized
/// gift valuation authority, partner eligibility, tier bounds and the closed execution gates.
/// </summary>
public sealed class CampaignContractRulesTests
{
    private static readonly Guid Seller = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995601");
    private static readonly Guid Partner = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995602");
    private static readonly Guid OtherPartner = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995603");
    private static readonly Guid Offer = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995604");
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Physical_cap_has_an_independent_exact_amount_and_preserves_zero()
    {
        var id = Guid.NewGuid();
        Assert.True(CampaignContractRules.IsValidBenefitCapShape(new(id, "quantity", null, 2.500001m, 6)));
        Assert.True(CampaignContractRules.IsValidBenefitCapShape(new(id, "quantity", null, 0m, 0)));
        Assert.True(CampaignContractRules.IsValidBenefitCapShape(new(id, "quantity", null, null, 0)));
        Assert.False(CampaignContractRules.IsValidBenefitCapShape(new(id, "quantity", 100, 1m, 0)));
        Assert.False(CampaignContractRules.IsValidBenefitCapShape(new(id, "money", 100, 1m, 0)));
        Assert.False(CampaignContractRules.IsValidBenefitCapShape(new(id, "quantity", null, 2.500001m, 5)));
    }

    [Fact]
    public void Quantity_wire_rejects_rounding_and_excess_scale()
    {
        Assert.True(CampaignQuantity.IsExact(0.000001m, 6));
        Assert.True(CampaignQuantity.IsExact(2.500001m, 6));
        Assert.False(CampaignQuantity.IsExact(2.500001m, 5));
        Assert.False(CampaignQuantity.IsExact(0.0000001m, 6));
        Assert.True(CampaignQuantity.IsExact(9007199254m, 6));
        Assert.True(CampaignQuantity.IsExact(9007199254.740990m, 6));
        Assert.False(CampaignQuantity.IsExact(9007199254.740991m, 6));
        Assert.False(CampaignQuantity.IsExact(9007199254.740992m, 6));
        Assert.Equal("2.500001", CampaignQuantity.ExactText(2.500001m));
    }

    [Fact]
    public void Lifecycle_matrix_matches_frozen_guard()
    {
        Assert.True(CampaignContractLifecycles.IsAllowedTransition("draft", "confirmed"));
        Assert.True(CampaignContractLifecycles.IsAllowedTransition("confirmed", "published"));
        Assert.True(CampaignContractLifecycles.IsAllowedTransition("published", "active"));
        Assert.True(CampaignContractLifecycles.IsAllowedTransition("active", "superseded"));
        Assert.False(CampaignContractLifecycles.IsAllowedTransition("draft", "active"));
        Assert.False(CampaignContractLifecycles.IsAllowedTransition("confirmed", "draft"));
        Assert.False(CampaignContractLifecycles.IsAllowedTransition("withdrawn", "draft"));
        Assert.False(CampaignContractLifecycles.IsAllowedTransition("superseded", "published"));
        Assert.False(CampaignContractLifecycles.IsAllowedTransition("draft", "unknown"));
    }

    [Fact]
    public void Shares_are_apportioned_by_largest_remainder_without_losing_minor_units()
    {
        Assert.Equal([3333L, 3333L, 3334L], CampaignContractRules.AllocateShares(10000, [3333, 3333, 3334]));
        Assert.Equal([1L, 1L, 1L], CampaignContractRules.AllocateShares(3, [3333, 3333, 3334]));
        Assert.Equal([333L, 333L, 334L], CampaignContractRules.AllocateShares(1000, [3333, 3333, 3334]));
        Assert.Equal(1000L, CampaignContractRules.AllocateShares(1000, [5000, 5000]).Sum());
        var fault = Assert.Throws<ContractOperationException>(() =>
            CampaignContractRules.AllocateShares(1000, [5000, 4000]));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, fault.Code);
    }

    [Fact]
    public void Authorized_gift_value_multiplies_awarded_quantity_and_rounds_half_away()
    {
        Assert.Equal(3000L, CampaignContractRules.ComputeAuthorizedGiftValueMinor(1000, 3, "per_unit"));
        Assert.Equal(2501L, CampaignContractRules.ComputeAuthorizedGiftValueMinor(1000, 2.5m + 0.0005m, "per_package"));
        Assert.Equal(5L, CampaignContractRules.ComputeAuthorizedGiftValueMinor(2, 2.5m, "per_unit"));
        Assert.Throws<ContractOperationException>(() =>
            CampaignContractRules.ComputeAuthorizedGiftValueMinor(1000, 1, "per_case"));
        Assert.Throws<ContractOperationException>(() =>
            CampaignContractRules.ComputeAuthorizedGiftValueMinor(0, 1, "per_unit"));
    }

    [Fact]
    public void Marketplace_defines_gift_reference_offer_only_when_it_funds_the_same_gift_benefit()
    {
        var platformFunded = new[] { new FundingAllocationInput(Guid.NewGuid(), "platform", null, null) };
        var sellerFunded = new[] { new FundingAllocationInput(Guid.NewGuid(), "seller", null, null) };
        var sharedPlatform = new[]
        {
            new FundingAllocationInput(Guid.NewGuid(), "platform", null, 4000),
            new FundingAllocationInput(Guid.NewGuid(), "partner", Partner, 6000),
        };
        Assert.Equal("marketplace", CampaignContractRules.ExpectedGiftOfferAuthority(platformFunded));
        Assert.Equal("supplier", CampaignContractRules.ExpectedGiftOfferAuthority(sellerFunded));
        Assert.Equal("marketplace", CampaignContractRules.ExpectedGiftOfferAuthority(sharedPlatform));

        var benefitId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var platformDocument = Document(GiftBenefit(benefitId, rowId),
            [DefaultPlan(FundingPlan("platform"))]);
        CampaignContractRules.ValidateDocument(platformDocument, Seller, new HashSet<Guid>());
        var sellerOverride = Document(GiftBenefit(benefitId, rowId),
            [DefaultPlan(FundingPlan("platform")), OverridePlan(benefitId, FundingPlan("seller"))]);
        CampaignContractRules.ValidateDocument(sellerOverride, Seller, new HashSet<Guid>());
    }

    [Fact]
    public void Bundle_gift_rows_require_a_valid_reference_offer()
    {
        var benefitId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var bundleId = Guid.NewGuid();
        var missingReference = GiftBenefit(benefitId, rowId) with
        {
            Family = "gift_bundle",
            GiftItems = [new GiftRowInput(rowId, "bundle", null, bundleId, 1, 1m)],
        };
        var fault = Assert.Throws<ContractOperationException>(() =>
            CampaignContractRules.ValidateDocument(Document(missingReference, [DefaultPlan(FundingPlan("platform"))]),
                Seller, new HashSet<Guid>()));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, fault.Code);

        var boundReference = missingReference with
        {
            GiftItems = [new GiftRowInput(rowId, "bundle", Offer, bundleId, 1, 1m)],
        };
        CampaignContractRules.ValidateDocument(Document(boundReference, [DefaultPlan(FundingPlan("platform"))]),
            Seller, new HashSet<Guid>());
    }

    [Fact]
    public void Partner_funding_requires_an_eligible_active_partner()
    {
        var benefitId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var document = Document(GiftBenefit(benefitId, rowId), [DefaultPlan(SharedPlan(Partner, 6000))]);
        Assert.Throws<ContractOperationException>(() =>
            CampaignContractRules.ValidateDocument(document, Seller, new HashSet<Guid>()));
        CampaignContractRules.ValidateDocument(document, Seller, new HashSet<Guid> { Partner });

        var duplicate = Document(GiftBenefit(benefitId, rowId), [DefaultPlan(new FundingPlanInput(
            Guid.NewGuid(), "campaign_default", null, "shared",
            [
                new FundingAllocationInput(Guid.NewGuid(), "partner", Partner, 3000),
                new FundingAllocationInput(Guid.NewGuid(), "partner", Partner, 7000),
            ]))]);
        Assert.Throws<ContractOperationException>(() =>
            CampaignContractRules.ValidateDocument(duplicate, Seller, new HashSet<Guid> { Partner, OtherPartner }));
    }

    [Fact]
    public void Tiered_benefit_bounds_must_be_ordered_and_never_overlap()
    {
        var benefitId = Guid.NewGuid();
        var tiers = new[]
        {
            new TierInput(Guid.NewGuid(), "quantity", 1, 5, null, null,
                [new TierComponentInput(Guid.NewGuid(), "percentage", 500, null)], [], []),
            new TierInput(Guid.NewGuid(), "quantity", 5, 10, null, null,
                [new TierComponentInput(Guid.NewGuid(), "percentage", 1000, null)], [], []),
        };
        var benefit = PercentageBenefit(benefitId) with
        {
            Form = "tiered", Family = null, PercentageBps = null, ReceiptMode = null, TierBasis = "quantity",
            TierMode = "final", QuantityPrecision = 0, Tiers = tiers,
        };
        var document = Document(benefit, [DefaultPlan(FundingPlan("platform"))]);
        var fault = Assert.Throws<ContractOperationException>(() =>
            CampaignContractRules.ValidateDocument(document, Seller, new HashSet<Guid>()));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, fault.Code);

        var fixedTiers = new[]
        {
            tiers[0] with { QuantityTo = 4 },
            tiers[1] with { QuantityFrom = 5 },
        };
        CampaignContractRules.ValidateDocument(Document(benefit with { Tiers = fixedTiers },
            [DefaultPlan(FundingPlan("platform"))]), Seller, new HashSet<Guid>());
    }

    [Fact]
    public void Publish_blockers_keep_owner_gates_closed_and_activation_keeps_gift_supply_gated()
    {
        var benefitId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var gift = Document(GiftBenefit(benefitId, rowId), [DefaultPlan(FundingPlan("platform"))]);
        Assert.Empty(CampaignContractRules.PublishBlockers(gift));
        var activation = CampaignContractRules.ActivationBlockers(gift);
        Assert.Contains("GATE-GIFT-SUPPLY-VALUATION-CONTRACT", activation);

        var partner = Document(GiftBenefit(benefitId, rowId), [DefaultPlan(SharedPlan(Partner, 6000))]);
        Assert.Contains("GATE-PARTNER-MASTER-REGISTRY", CampaignContractRules.PublishBlockers(partner));

        var codeLimits = Limits("code", "save-10");
        var coupon = Document(GiftBenefit(benefitId, rowId), [DefaultPlan(FundingPlan("platform"))], codeLimits);
        Assert.Contains("GATE-COUPON-CODE-POLICY", CampaignContractRules.PublishBlockers(coupon));
        Assert.Equal("SAVE-10", CampaignContractRules.NormalizeCouponCode(codeLimits.CouponCode));
    }

    [Fact]
    public void Fingerprint_is_stable_across_surrogate_identities_and_sensitive_to_material_terms()
    {
        var revisionId = Guid.NewGuid();
        var benefitId = Guid.NewGuid();
        var revision = CampaignContractRevision.CreateDraft(revisionId, Guid.NewGuid(), 1, "Campaign", Seller,
            "IR", "IRR", Now.AddDays(1), null, null, new string('0', 64), Now);

        var before = Fingerprint(revision, revisionId, benefitId, 1000);
        var reidentified = CampaignContractRevision.CreateDraft(Guid.NewGuid(), revision.CampaignId, 1, "Campaign",
            Seller, "IR", "IRR", Now.AddDays(1), null, null, new string('0', 64), Now);
        var after = Fingerprint(reidentified, Guid.NewGuid(), Guid.NewGuid(), 1000);
        Assert.Equal(before, after);

        var changed = Fingerprint(revision, revisionId, benefitId, 1500);
        Assert.NotEqual(before, changed);
        Assert.Equal(64, before.Length);
        Assert.Matches("^[0-9a-f]{64}$", before);
    }

    [Fact]
    public void Items_price_matrix_requires_canonical_binding_at_row_creation()
    {
        var legacy = PercentageBenefit(Guid.NewGuid()) with
        {
            Family = "set_price", PercentageBps = null, SetPriceVariant = "unit",
            SetPriceTargets = [new SetPriceTargetInput(Guid.NewGuid(), Offer, 50, "IRR")]
        };
        CampaignScopedPriceMatrix.RequireShape(legacy, requireBinding: true);
        var matrix = legacy with { SetPriceScopeMode = "items" };
        CampaignScopedPriceMatrix.RequireShape(matrix, requireBinding: false);
        Assert.Throws<ContractOperationException>(() => CampaignBenefit.Create(Guid.NewGuid(), 0, matrix, Now));
        var bound = matrix with { SetPriceScopeBinding = new string('a', 64) };
        var row = CampaignBenefit.Create(Guid.NewGuid(), 0, bound, Now);
        Assert.Equal("items", row.SetPriceScopeMode);
        Assert.Equal(bound.SetPriceScopeBinding, row.SetPriceScopeBinding);
        Assert.Throws<ContractOperationException>(() => CampaignScopedPriceMatrix.RequireShape(
            bound with { Family = "percentage_off" }, requireBinding: true));
        Assert.Throws<ContractOperationException>(() => CampaignScopedPriceMatrix.RequireShape(
            bound with { SetPriceScopeMode = null }, requireBinding: true));
    }

    private static string Fingerprint(CampaignContractRevision revision, Guid revisionId, Guid benefitId, int bps)
    {
        var benefit = CampaignBenefit.Create(revisionId, 0, PercentageBenefit(benefitId, bps), Now);
        var plan = CampaignFundingPlan.Create(revisionId, FundingPlan("platform"), Now);
        var allocation = CampaignFundingAllocation.Create(revisionId, plan.PlanId, 0,
            new FundingAllocationInput(Guid.NewGuid(), "platform", null, null));
        var limits = CampaignLimits.Create(revisionId, Limits("auto", null), Now);
        return CampaignContractFingerprint.Compute("scope", revision, [benefit], [], [], [], [], [], [], [], [plan],
            [allocation], [], limits, [], [], []);
    }

    private static CampaignContractDocument Document(BenefitInput benefit, FundingPlanInput[] plans,
        LimitsInput? limits = null) =>
        new("IRR", null, [benefit], plans, limits ?? Limits("auto", null));

    private static BenefitInput PercentageBenefit(Guid benefitId, int bps = 1000) =>
        new(benefitId, "single", "percentage_off", null, null, null, "once", null, null, bps, null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, [], [], [], [], [], []);

    private static BenefitInput GiftBenefit(Guid benefitId, Guid giftRowId) =>
        new(benefitId, "single", "gift_product", null, null, null, "once", null, null, null, null, null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null,
            [new GiftRowInput(giftRowId, "offer", Offer, null, null, 1m)],
            [], [], [], [], []);

    private static FundingPlanInput FundingPlan(string mode) =>
        mode == "platform"
            ? new FundingPlanInput(Guid.NewGuid(), "campaign_default", null, "platform",
                [new FundingAllocationInput(Guid.NewGuid(), "platform", null, null)])
            : new FundingPlanInput(Guid.NewGuid(), "campaign_default", null, "seller",
                [new FundingAllocationInput(Guid.NewGuid(), "seller", null, null)]);

    private static FundingPlanInput DefaultPlan(FundingPlanInput plan) => plan with { PlanScope = "campaign_default", BenefitId = null };

    private static FundingPlanInput SharedPlan(Guid partnerId, int partnerBps) =>
        new(Guid.NewGuid(), "campaign_default", null, "shared",
        [
            new FundingAllocationInput(Guid.NewGuid(), "platform", null, 10000 - partnerBps),
            new FundingAllocationInput(Guid.NewGuid(), "partner", partnerId, partnerBps),
        ]);

    private static FundingPlanInput OverridePlan(Guid benefitId, FundingPlanInput plan) =>
        plan with { PlanScope = "benefit_override", BenefitId = benefitId };

    private static LimitsInput Limits(string claimPolicy, string? coupon) =>
        new("limited", 1_000_000, 100, 2, "campaign", 500_000, claimPolicy, coupon, []);
}

public sealed class CampaignScopedPriceMatrixTests
{
    [Fact]
    public void Currency_scale_is_exact_and_not_inferred()
    {
        Assert.True(CampaignScopedPriceMatrix.TryToMinor(12.34m, 2, out var usd));
        Assert.Equal(1234L, usd);
        Assert.True(CampaignScopedPriceMatrix.TryToMinor(120000m, 0, out var irr));
        Assert.Equal(120000L, irr);
        Assert.False(CampaignScopedPriceMatrix.TryToMinor(12.345m, 2, out _));
        Assert.False(CampaignScopedPriceMatrix.TryToMinor(1.5m, 0, out _));
        Assert.False(CampaignScopedPriceMatrix.TryToMinor(decimal.MaxValue, 4, out _));
    }

    [Fact]
    public void Matrix_must_be_exact_and_binding_ignores_row_order()
    {
        var seller = Guid.NewGuid();
        var facts = Enumerable.Range(0, 60).Select(_ =>
            new ScopedPriceOfferFact(Guid.NewGuid(), seller, 1000, "USD")).ToArray();
        var rows = facts.Select((fact, i) => new SetPriceTargetInput(Guid.NewGuid(), fact.OfferId, 100 + i, "USD")).ToArray();
        var binding = CampaignScopedPriceMatrix.RequireExactTargets(true, facts, rows, "IR", "USD", seller);
        Assert.Equal(binding, CampaignScopedPriceMatrix.RequireExactTargets(true, facts.Reverse().ToArray(),
            rows.Reverse().ToArray(), "IR", "USD", seller));
        Assert.Throws<ContractOperationException>(() => CampaignScopedPriceMatrix.RequireExactTargets(false, facts, rows, "IR", "USD", seller));
        Assert.Throws<ContractOperationException>(() => CampaignScopedPriceMatrix.RequireExactTargets(true, facts, rows[..59], "IR", "USD", seller));
        Assert.Throws<ContractOperationException>(() => CampaignScopedPriceMatrix.RequireExactTargets(true, facts,
            rows[..59].Append(rows[0]).ToArray(), "IR", "USD", seller));
        Assert.Throws<ContractOperationException>(() => CampaignScopedPriceMatrix.RequireExactTargets(true, facts,
            rows[..59].Append(rows[59] with { SpecialPriceMinor = 1000 }).ToArray(), "IR", "USD", seller));
        Assert.Throws<ContractOperationException>(() => CampaignScopedPriceMatrix.RequireExactTargets(true, facts, rows, "IR", "IRR", seller));
        Assert.Throws<ContractOperationException>(() => CampaignScopedPriceMatrix.RequireExactTargets(true,
            facts.Append(new ScopedPriceOfferFact(Guid.NewGuid(), seller, 1000, "USD")).ToArray(),
            rows, "IR", "USD", seller));
    }
}
