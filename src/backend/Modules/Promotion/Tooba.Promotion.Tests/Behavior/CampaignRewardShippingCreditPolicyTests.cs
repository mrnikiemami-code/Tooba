using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly Guid Seller = Id(700);
    private static readonly Guid OtherSeller = Id(701);
    private static readonly DateTimeOffset At = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);
    private static readonly string Fingerprint = new('a', 64);
    private static readonly string PlanFingerprint = new('b', 64);

    private static BenefitInput Benefit(string family) =>
        new(BenefitId: Id(800), Form: "single", Family: family, TierBasis: null, TierMode: null,
            QuantityPrecision: null, ReceiptMode: "once", RepeatStep: null, RepeatCap: null,
            PercentageBps: null, AmountMinor: null, FixedMode: null, SetPriceVariant: null,
            BundleId: null, BundleRevision: null, BundleCompositionMode: null, ChooseNCount: null,
            BundlePriceMinor: null, ChooseCount: null, ShippingDiscountKind: null, ShippingMethodScope: null,
            ShippingPercentageBps: null, ShippingAmountMinor: null, CreditVersion: null, CreditKind: null,
            CreditPercentageBps: null, CreditAmountMinor: null, CreditExpiryKind: null, CreditExpiryDays: null,
            LoyaltyVersion: null, LoyaltyAwardMode: null, LoyaltyFixedPoints: null, LoyaltyIncrementMinor: null,
            LoyaltyPointsPerIncrement: null, GiftItems: [], SetPriceTargets: [], CombinationItems: [],
            ShippingMethods: [], Tiers: [], Caps: []);

    private static BenefitInput Shipping(string kind, string methodScope = "all_authorized",
        IReadOnlyList<string>? methods = null, long? cap = null) =>
        Benefit("shipping_discount") with
        {
            ShippingDiscountKind = kind, ShippingMethodScope = methodScope,
            ShippingMethods = methods ?? [], ShippingPercentageBps = kind == "percentage" ? 5000 : null,
            ShippingAmountMinor = kind == "fixed" ? 200000 : null,
            Caps = cap is long c ? [new(Id(800), "money", c)] : []
        };

    private static BenefitInput Credit(string kind = "percentage", long? cap = null) =>
        Benefit("cashback") with
        {
            CreditVersion = 2, CreditKind = kind,
            CreditPercentageBps = kind == "percentage" ? 1000 : null,
            CreditAmountMinor = kind == "fixed" ? 5000000 : null,
            CreditExpiryKind = "days", CreditExpiryDays = 30,
            Caps = cap is long c ? [new(Id(800), "money", c)] : []
        };

    private static CampaignRewardSnapshotTerms Terms(BenefitInput b, long? orderCap = null, Guid? seller = null)
        => new(1, 1, Id(900), Id(901), seller ?? Seller, Fingerprint, Id(902), Id(903), 1, 0,
            new("IRR", null, [b], [], new("unlimited", null, null, null, null, orderCap, "automatic", null, [])), false, []);

    private static CampaignRewardScopeStamp Stamp(params int[] ids) =>
        new(Id(999), 2, Id(900), Id(901), Fingerprint, "IRR", 0,
            ids.Select(Id).ToArray());

    private static CampaignRewardShippingGroup Group(int group, long fee, Guid seller, string method, params int[] ids)
        => new(Id(group), seller, method, ids.Select(Id).ToArray(),
            new(Id(999), 2, 5, Id(group), seller, method, "IRR", 0, seller, "seller",
                "capture-" + group, 6, "quote-" + group, At.AddHours(-1), At.AddHours(1), fee));

    private static CampaignRewardShippingSelection Selection(params CampaignRewardShippingGroup[] groups) =>
        new(Id(999), 2, 5, "IRR", true, groups);

    private static IReadOnlyDictionary<Guid, Guid> Sellers =>
        new Dictionary<Guid, Guid> { [Id(1)] = Seller, [Id(2)] = Seller, [Id(3)] = OtherSeller };

    private static CampaignRewardShippingProposal Ship(BenefitInput b, CampaignRewardShippingSelection? selection,
        CampaignRewardScopeStamp? stamp = null, long? orderCap = null) =>
        CampaignRewardShippingPolicy.Calculate(Terms(b, orderCap), b, stamp ?? Stamp(1),
            0, At, Sellers, selection);

    [Theory]
    [InlineData("free", 300000L)]
    [InlineData("percentage", 150000L)]
    [InlineData("fixed", 200000L)]
    public void Actual_selected_fee_is_the_only_shipping_basis(string kind, long expected)
    {
        var result = Ship(Shipping(kind), Selection(Group(10, 300000, Seller, "post", 1)));
        Assert.Equal(CampaignRewardDeferredStatus.Calculated, result.Status);
        Assert.Equal(expected, result.Calculation!.DiscountMinor);
        Assert.Equal(300000L, result.Calculation.EligibleChargeMinor);
        Assert.Equal(expected, Assert.Single(result.Calculation.Groups).DiscountMinor);
        Assert.Contains("GATE-SHIPPING-QUOTE-SCOPE", result.ExecutionGates);
    }

    [Fact]
    public void Shipping_unknown_is_not_zero_and_expired_or_foreign_quote_is_blocked()
    {
        var b = Shipping("free");
        var g = Group(10, 0, Seller, "post", 1);
        Assert.Equal(CampaignRewardDeferredStatus.NoAward, Ship(b, Selection(g)).Status);
        foreach (var bad in new CampaignRewardShippingSelection?[]
        {
            null, Selection(g) with { Complete = false },
            Selection(g with { Charge = null }),
            Selection(g with { Charge = g.Charge! with { ValidUntil = At } }),
            Selection(g with { Charge = g.Charge! with { CartVersion = 1 } }),
            Selection(g with { Charge = g.Charge! with { SellerId = OtherSeller } }),
            Selection(g with { Charge = g.Charge! with { SelectionRevision = 4 } }),
            Selection(g with { Charge = g.Charge! with { Currency = "USD" } })
        })
        {
            var result = Ship(b, bad);
            Assert.Equal(CampaignRewardDeferredStatus.Blocked, result.Status);
            Assert.Null(result.Calculation);
        }
    }

    [Fact]
    public void Missing_coverage_and_unproved_fulfillment_owner_never_become_zero_shipping()
    {
        var b = Shipping("free");
        var g = Group(10, 100, Seller, "post", 1);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked, Ship(b, Selection()).Status);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked, Ship(b, Selection(g), Stamp(1, 2)).Status);
        Assert.Equal(CampaignRewardDeferredStatus.NoAward,
            Ship(b, Selection() with { NonShippablePaidLineIds = [Id(1)] }).Status);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked,
            Ship(b, Selection(g) with { NonShippablePaidLineIds = [Id(1)] }).Status);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked,
            Ship(b, Selection(g with { Charge = g.Charge! with { FulfillmentOwnerId = OtherSeller } })).Status);
        var platform = g with { Charge = g.Charge! with { FulfillmentOwnerKind = "platform", FulfillmentOwnerId = Id(77) } };
        Assert.Equal(CampaignRewardDeferredStatus.Blocked, Ship(b, Selection(platform)).Status);
        Assert.Equal(CampaignRewardDeferredStatus.Calculated, Ship(b, Selection(platform with {
            FulfillmentOwnerKind = "platform", FulfillmentOwnerId = Id(77) })).Status);
    }

    [Fact]
    public void Exact_method_scope_and_seller_attribution_are_required()
    {
        var g = Group(10, 300000, Seller, "post", 1);
        var foreign = Group(11, 500000, OtherSeller, "post", 3);
        Assert.Equal(CampaignRewardDeferredStatus.Invalid, Ship(Shipping("free", "selected"), Selection(g)).Status);
        Assert.Equal(CampaignRewardDeferredStatus.Invalid,
            Ship(Shipping("free", "selected", ["post", "post"]), Selection(g)).Status);
        Assert.Equal(CampaignRewardDeferredStatus.NoAward,
            Ship(Shipping("free", "selected", ["express"]), Selection(g)).Status);
        Assert.Equal(300000L, Ship(Shipping("free"), Selection(g, foreign)).Calculation!.DiscountMinor);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked,
            Ship(Shipping("free"), Selection(Group(10, 300000, Seller, "post", 1, 2))).Status);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked,
            Ship(Shipping("free"), Selection(Group(10, 300000, Seller, "post", 1, 3))).Status);
    }

    [Fact]
    public void Shipping_rounds_once_and_allocates_cap_exactly_without_duplicate_fixed_awards()
    {
        var first = Group(10, 1, Seller, "post", 1);
        var second = Group(11, 1, Seller, "post", 2);
        var stamp = Stamp(1, 2);
        var result = Ship(Shipping("percentage"), Selection(second, first), stamp).Calculation!;
        Assert.Equal(1L, result.DiscountMinor);
        Assert.Equal(1L, result.Groups.Sum(g => g.DiscountMinor));
        Assert.Equal(result.Groups.Select(g => g.DiscountMinor),
            Ship(Shipping("percentage"), Selection(first, second), stamp).Calculation!.Groups.Select(g => g.DiscountMinor));
        Assert.Equal(CampaignRewardDeferredStatus.Blocked,
            Ship(Shipping("fixed"), Selection(first, second), stamp).Status);
        Assert.Equal(1L, Ship(Shipping("fixed") with { ShippingAmountMinor = 500000 }, Selection(first)).Calculation!.DiscountMinor);
        Assert.Equal(0L, Ship(Shipping("free", cap: 0), Selection(first)).Calculation!.DiscountMinor);
        Assert.Equal(1L, Ship(Shipping("free"), Selection(first, second), stamp, orderCap: 1).Calculation!.DiscountMinor);
    }

    private static CampaignRewardPaidMoneyBasis PaidBasis()
    {
        var line = new EligibilityPurchase(Id(1), Id(100), Seller, Id(101), Id(102),
            1, 5000000, 5000000, null, PriceId: Id(200))
        {
            RewardFacts = new(Id(1), new(Id(703), 0, null, QuantityRoundingMode.Nearest),
                new(Id(100), Id(101), Seller, true, false, null), null,
                new(Id(200), "Base", "v1", At, null, "IRR", null, null, false))
        };
        Assert.True(CampaignRewardCurrency.TryCreate("IRR", 0, out var currency));
        Assert.True(CampaignRewardPaidBasisCompiler.TryCompile(currency, QuantityRoundingMode.Nearest,
            QuantityRoundingMode.Nearest, At, [line], out var result, out var blocker), blocker);
        return result!;
    }

    private static CampaignRewardSelectedNetBasis Selected(long discount = 1000000, long? allowance = null) =>
        new(Stamp(1), Id(800), Id(904), PlanFingerprint, [new(Id(1), Id(200), 5000000, discount)], allowance);

    private static CampaignRewardCreditProposal Cashback(BenefitInput b, CampaignRewardSelectedNetBasis? selected,
        long? orderCap = null) =>
        CampaignRewardCreditPolicy.Calculate(Terms(b, orderCap), b, Stamp(1), 0, PaidBasis(), selected);

    [Fact]
    public void Credit_waits_for_final_plan_then_uses_net_not_gross_and_release_duration()
    {
        var b = Credit();
        var pending = Cashback(b, null);
        Assert.Equal(CampaignRewardDeferredStatus.PendingNetBasis, pending.Status);
        Assert.Null(pending.Calculation);
        var result = Cashback(b, Selected());
        Assert.Equal(CampaignRewardDeferredStatus.Calculated, result.Status);
        var credit = result.Calculation!;
        Assert.Equal(4000000L, credit.Merchandise.NetMinor);
        Assert.Equal(1000000L, credit.Merchandise.DirectDiscountMinor);
        Assert.Equal(400000L, credit.DeferredCreditMinor);
        Assert.Equal("days", credit.ExpiryKind);
        Assert.Equal(30, credit.ExpiryDays);
        Assert.Equal(Id(904), credit.Merchandise.SelectedPlanId);
        Assert.Contains("GATE-CREDIT-REDEMPTION-RELEASE", result.ExecutionGates);
    }

    [Fact]
    public void Credit_rejects_stale_plan_and_missing_duplicate_or_invalid_direct_allocations()
    {
        var b = Credit();
        var proof = Selected();
        foreach (var bad in new[]
        {
            proof with { Scope = Stamp(1) with { CartVersion = 1 } },
            proof with { Scope = Stamp(1) with { RevisionId = Id(999) } },
            proof with { Scope = Stamp(1) with { Currency = "USD" } },
            proof with { BenefitId = Id(999) },
            proof with { SelectedPlanId = Guid.Empty },
            proof with { Lines = [] },
            proof with { Scope = Stamp(1, 1), Lines = [proof.Lines[0], proof.Lines[0]] },
            proof with { Lines = [proof.Lines[0] with { PriceId = Id(201) }] },
            proof with { Lines = [proof.Lines[0] with { BaseMinor = 6000000 }] },
            Selected(5000001), Selected(-1)
        })
        {
            var result = Cashback(b, bad);
            Assert.Equal(CampaignRewardDeferredStatus.Blocked, result.Status);
            Assert.Null(result.Calculation);
        }
    }

    [Fact]
    public void Credit_fixed_net_cap_zero_net_and_remaining_order_cap_follow_frozen_terms()
    {
        Assert.Equal(4000000L, Cashback(Credit("fixed"), Selected()).Calculation!.DeferredCreditMinor);
        Assert.Equal(0L, Cashback(Credit("fixed"), Selected(5000000)).Calculation!.DeferredCreditMinor);
        Assert.Equal(0L, Cashback(Credit(cap: 0), Selected()).Calculation!.DeferredCreditMinor);
        Assert.Equal(250000L, Cashback(Credit(cap: 250000), Selected()).Calculation!.DeferredCreditMinor);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked, Cashback(Credit(), Selected(), 300000).Status);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked, Cashback(Credit(), Selected(allowance: 300001), 300000).Status);
        Assert.Equal(200000L, Cashback(Credit(), Selected(allowance: 200000), 300000).Calculation!.DeferredCreditMinor);
        Assert.Equal(0L, Cashback(Credit(), Selected(allowance: 0), 0).Calculation!.DeferredCreditMinor);
        Assert.Equal(CampaignRewardDeferredStatus.Invalid,
            Cashback(Credit() with { CreditExpiryDays = 0 }, Selected()).Status);
        Assert.Equal(CampaignRewardDeferredStatus.Invalid,
            Cashback(Credit() with { CreditVersion = 1 }, Selected()).Status);
    }

    [Fact]
    public void Preview_fence_accepts_only_exact_pending_or_blocked_diagnostics_without_money()
    {
        var shipping = Shipping("free");
        var credit = Credit() with { BenefitId = Id(801) };
        var terms = Terms(shipping);
        terms = terms with { Document = terms.Document with { Benefits = [shipping, credit] } };
        var stamp = Stamp(1);
        var ships = CampaignRewardShippingPolicy.CalculateIndependent(terms, stamp, 0, At, null, null);
        var credits = CampaignRewardCreditPolicy.PrepareIndependent(terms, stamp, 0, PaidBasis());
        var s = Assert.Single(ships);
        var c = Assert.Single(credits);
        Assert.Equal(CampaignRewardDeferredStatus.Blocked, s.Status);
        Assert.Equal(CampaignRewardDeferredStatus.PendingNetBasis, c.Status);
        Assert.Null(s.Calculation);
        Assert.Null(c.Calculation);
        var decision = new CampaignCartEligibilityDecision("IRR", terms.CampaignId, terms.RevisionId, 1,
            terms.PromotionId, terms.PromotionVersionId, 1, terms.TermsFingerprint, true, "ELIGIBLE",
            [Id(1)], [], [], []);
        bool Match(CampaignCartEligibilityDecision final, IReadOnlyList<CampaignRewardShippingProposal> sp,
            IReadOnlyList<CampaignRewardCreditProposal> cp, int version = 2) =>
            CampaignRewardDeferredPreviewFence.Matches(Id(999), version, final, terms, sp, cp);

        Assert.True(Match(decision, ships, credits));
        Assert.False(Match(decision, ships, credits, 3));
        Assert.False(Match(decision with { Eligible = false }, ships, credits));
        Assert.False(Match(decision with { LineIds = [Id(2)] }, ships, credits));
        Assert.False(Match(decision with { RevisionId = Id(999) }, ships, credits));
        Assert.False(Match(decision with { TermsFingerprint = PlanFingerprint }, ships, credits));
        Assert.False(Match(decision with { Currency = "USD" }, ships, credits));
        Assert.False(Match(decision, [], credits));
        Assert.False(Match(decision, [s, s], credits));
        Assert.False(Match(decision, ships, [c with { Scope = stamp with { CurrencyScale = 2 } }]));
        Assert.False(Match(decision, ships, [c with { BenefitId = Id(999) }]));
        Assert.False(Match(decision, [s with { Calculation = new(100, 100, null, null, []) }], credits));
        Assert.False(Match(decision, ships, [c with { Status = CampaignRewardDeferredStatus.Calculated }]));
        Assert.False(Match(decision, ships, [c with { ExecutionGates = [] }]));
        var calculated = CampaignRewardCreditPolicy.Calculate(terms, credit, stamp, 0, PaidBasis(),
            Selected() with { BenefitId = credit.BenefitId });
        Assert.Equal(CampaignRewardDeferredStatus.Calculated, calculated.Status);
        Assert.False(Match(decision, ships, [calculated]));
    }

    private static CampaignRewardWorkBudget StageBudget() => new(new(100000, 4000000));

    private sealed class ShippingStageVerifier(string gate) : ICampaignExecutionGateVerifier
    {
        public string GateId => gate;
        public CampaignGateEvidence? Verify(CampaignGateContext c, CampaignCompositionPolicySnapshot policy,
            CancellationToken token) => new(gate, c.CampaignId, c.RevisionId, c.CommercialRevision, c.Scope,
                policy.Identity, "TEST-ONLY-GATE", policy.EffectiveFrom, policy.EffectiveTo);
    }

    private static EligibilityPurchase StagePurchase(int number, Guid seller, long priceMinor = 5000000, DateTimeOffset? at = null) =>
        new(Id(number), Id(100 + number), seller, Id(200 + number), Id(300 + number),
            1, priceMinor, priceMinor, null, PriceId: Id(400 + number))
        {
            RewardFacts = new(Id(number), new(Id(703), 0, null, QuantityRoundingMode.Nearest),
                new(Id(100 + number), Id(200 + number), seller, true, false, null), null,
                new(Id(400 + number), "Base", "v1", at ?? At, null, "IRR", null, null, false))
        };

    private sealed record ShippingFixture(CampaignSelectedMerchandiseBasis Basis, CampaignCompositionPolicySnapshot Policy,
        CampaignSelectedMerchandiseCampaign Source, CampaignCompositionAuthorityFacts Authority,
        CampaignSelectedShippingOwnerEvidence Evidence)
    {
        internal CampaignSelectedShippingPhaseResult Run(CampaignSelectedShippingOwnerEvidence? evidence,
            CampaignCompositionAuthorityFacts? authority = null, CampaignSelectedMerchandiseCampaign? source = null) =>
            CampaignSelectedShippingPhase.Calculate(Basis, authority ?? Authority, [source ?? Source], Policy, [],
                evidence, StageBudget(), default);
    }

    private static ShippingFixture Stage(BenefitInput[] benefits, CampaignRewardShippingSelection? selection = null,
        Guid[]? matched = null, bool secondSeller = true, long? orderCap = null, bool creditCapApproved = false, bool directCapApproved = false, bool tierApproved = false, long purchaseMinor = 5000000,
        CampaignCompositionObjective objective = CampaignCompositionObjective.MaximizeDirectPayableReduction,
        CampaignCompositionPriority priority = CampaignCompositionPriority.NoPriority, int? maximumStack = null,
        CampaignPolicyScope? scopeOverride = null, DateTimeOffset? atOverride = null, Guid? cartOverride = null,
        CampaignRewardSnapshotTerms? termsOverride = null)
    {
        var at = atOverride ?? At;
        var cartId = cartOverride ?? Id(999);
        var seller2 = secondSeller ? OtherSeller : Seller;
        var paid = new[] { StagePurchase(1, Seller, purchaseMinor, at), StagePurchase(2, seller2, purchaseMinor, at) };
        var scope = scopeOverride ?? new CampaignPolicyScope("test", ToobaEdition.Marketplace, null, Id(880), "IR");
        var basis = CampaignSelectedMerchandiseBasisCompiler.Prepare(scope, cartId, 2, at, "IRR", 0,
            QuantityRoundingMode.Nearest, paid, StageBudget(), default).Basis!;
        var policy = CampaignCompositionPolicySnapshotFactory.Create(1, scope, "TEST-ONLY-APPROVAL", at.AddDays(-1), at.AddDays(1),
            new(CampaignCompetitionScope.CurrencyPartition, maximumStack ?? (priority == CampaignCompositionPriority.ExplicitOwnerOrder ? 1 : 4), objective,
                priority, CampaignCompositionTie.BlockDifferentCommitments,
                CampaignPricePrecedence.SetPriceFirst, CampaignOverlapRule.DisallowSharedQuantity, 0,
                [CampaignDiscountFamily.Percentage, CampaignDiscountFamily.Fixed, CampaignDiscountFamily.Tier],
                TierConsumption: tierApproved ? CampaignTierConsumptionRule.WholeAvailableScopeWithResidualThreshold : CampaignTierConsumptionRule.Unspecified,
                CreditOrderCap: creditCapApproved ? CampaignCreditOrderCapRule.PreserveDirectThenSinglePercentageCredit
                    : CampaignCreditOrderCapRule.Unspecified,
                DirectOrderCap: directCapApproved ? CampaignDirectOrderCapRule.UniqueMonetaryBenefitPerPhase
                    : CampaignDirectOrderCapRule.Unspecified),
            StageBudget(), default);
        var terms = termsOverride ?? Terms(benefits[0], orderCap);
        terms = terms with { Document = terms.Document with { Benefits = benefits } };
        var id = new CampaignCompositionCandidateId(terms.CampaignId, terms.RevisionId);
        var gates = CampaignExecutionGateCatalog.AlwaysRequired.Concat(CampaignExecutionGateCatalog.OwnerGates)
            .Concat(CampaignExecutionGateCatalog.LocalProofGates).Distinct(StringComparer.Ordinal).ToArray();
        var report = CampaignExecutionGatePolicy.Evaluate(new(id.CampaignId, id.RevisionId, 1, scope,
            policy.Identity, at), policy, gates, gates.Select(g => new ShippingStageVerifier(g)).ToArray(),
            StageBudget(), default);
        var candidate = new CampaignCompositionCandidate(id, 1, terms.TermsFingerprint, basis.Money.Currency,
            Seller, true, benefits.Select(b => b.BenefitId).ToArray(), matched ?? [Id(1)], [Seller], true, [], gates, report);
        var source = new CampaignSelectedMerchandiseCampaign(candidate, terms, new Dictionary<Guid, CampaignRewardSetPriceMatrixProof>(),
            PayloadHash: new string('d', 64));
        selection ??= Selection(Group(10, 300000, Seller, "post", 1), Group(11, 500000, seller2, "express", 2))
            with { NonShippablePaidLineIds = [] };
        if (atOverride.HasValue || cartOverride.HasValue)
            selection = selection with
            {
                CartId = cartId,
                Groups = selection.Groups.Select(g => g with
                {
                    Charge = g.Charge! with { CartId = cartId, ValidFrom = at.AddHours(-1), ValidUntil = at.AddHours(1) }
                }).ToArray()
            };
        var refs = selection.Groups.ToDictionary(g => g.GroupId, g => "TEST-ONLY-GROUP-" + g.GroupId.ToString("N"));
        var resources = basis.Money.Groups.SelectMany(g => g.Lines.Select(l => new CampaignCompositionResourceAuthority(
            new(CampaignCompositionResourceKind.PaidLine, g.Key.SellerId, l.LineId), g.Key.QuantityPrecision,
            l.ScaledQuantity, "TEST-ONLY-LINE", []))).Concat(selection.Groups.Select(g => new CampaignCompositionResourceAuthority(
                new(CampaignCompositionResourceKind.ShipmentGroup, g.SellerId, g.GroupId), 0, 1, refs[g.GroupId], g.PaidLineIds))).ToArray();
        var authority = new CampaignCompositionAuthorityFacts(true, scope, basis.CartId, basis.CartVersion, basis.Money.Currency,
            at, new string('c', 64), basis.Money.TotalMinor + selection.Groups.Sum(g => g.Charge!.ChargeMinor),
            policy.Identity, resources, 1, 5, "TEST-ONLY-SELECTION");
        var proof = new CampaignSelectedShippingOwnerEvidence(scope, basis.Money.Currency, at, authority.BaselineFingerprint,
            policy.Identity, 1, authority.ShippingSelectionProofReference!, selection, refs);
        return new(basis, policy, source, authority, proof);
    }

    [Fact]
    public void Selected_shipping_reconciles_full_charge_after_actual_merchandise_and_leaves_credit_deferred()
    {
        var cash = Benefit("percentage_off") with { BenefitId = Id(801), PercentageBps = 1000 };
        var credit = Credit() with { BenefitId = Id(802) };
        var f = Stage([Shipping("percentage"), cash, credit]);
        var result = f.Run(f.Evidence);
        Assert.Equal(CampaignSelectedShippingPhaseStatus.Prepared, result.Status);
        var p = result.Preview!;
        Assert.Equal(10000000L, p.GiftPhase.Merchandise.OriginalMinor);
        Assert.Equal(9500000L, p.GiftPhase.Merchandise.RemainingMinor);
        Assert.Equal(800000L, p.OriginalShippingMinor);
        Assert.Equal(650000L, p.RemainingShippingMinor);
        Assert.Equal(10800000L, p.OriginalDirectPayableMinor);
        Assert.Equal(10150000L, p.RemainingDirectPayableMinor);
        Assert.Equal(150000L, p.Groups.Single(g => g.Charge.GroupId == Id(10)).RemainingMinor);
        Assert.Equal(500000L, p.Groups.Single(g => g.Charge.GroupId == Id(11)).RemainingMinor); // unrelated charge
        Assert.Equal(Id(10), Assert.Single(Assert.Single(p.Shipping).ShipmentSlices).Key.SubjectId);
        Assert.Equal(credit.BenefitId, Assert.Single(p.DeferredBenefits).BenefitId);
        Assert.Equal(1L, Assert.Single(Assert.Single(p.GiftPhase.Merchandise.Steps).QuantitySlices).QuantityScaled);
    }

    [Fact]
    public void Selected_shipping_blocks_missing_or_stale_owner_proof_even_outside_candidate()
    {
        var f = Stage([Shipping("free")]);
        var e = f.Evidence;
        var s = e.Selection;
        var g = s.Groups[1];
        foreach (var bad in new CampaignSelectedShippingOwnerEvidence?[]
        {
            null, e with { BaselineFingerprint = PlanFingerprint }, e with { SelectionProofReference = "STALE" },
            e with { SalesChannel = 2 }, e with { GroupProofReferences = new Dictionary<Guid, string>() },
            e with { Selection = s with { SelectionRevision = 6 } },
            e with { Selection = s with { NonShippablePaidLineIds = null } },
            e with { Selection = s with { Groups = [s.Groups[0]] } },
            e with { Selection = s with { Groups = [s.Groups[0], g with { Charge = null }] } },
            e with { Selection = s with { Groups = [s.Groups[0], g with { Charge = g.Charge! with { ValidUntil = At } }] } },
            e with { Selection = s with { Groups = [s.Groups[0], g with { PaidLineIds = [Id(1)] }] } },
            e with { Selection = s with { NonShippablePaidLineIds = [Id(1)] } },
            e with { Selection = s with { Groups = [s.Groups[0], g with { Charge = g.Charge! with
                { CaptureId = s.Groups[0].Charge!.CaptureId, QuoteId = s.Groups[0].Charge!.QuoteId } }] } }
        })
        {
            var result = f.Run(bad);
            Assert.Equal(CampaignSelectedShippingPhaseReason.UnprovedShippingBasis, result.Reason);
            Assert.Null(result.Preview);
        }
        Assert.Null(f.Run(e, f.Authority with { OriginalDirectPayableMinor = f.Authority.OriginalDirectPayableMinor + 1 }).Preview);
        Assert.Null(f.Run(e, f.Authority with { ShippingSelectionRevision = null }).Preview);
    }

    [Fact]
    public void Selected_shipping_no_award_is_not_a_consumption_and_invariants_must_be_fulfilled()
    {
        var f = Stage([Shipping("free", "selected", ["express"])]);
        var p = f.Run(f.Evidence).Preview!;
        Assert.Empty(Assert.Single(p.Shipping).ShipmentSlices);
        Assert.Equal(p.OriginalShippingMinor, p.RemainingShippingMinor);
        var resource = f.Authority.Resources.Single(r => r.Key.Kind == CampaignCompositionResourceKind.ShipmentGroup
            && r.Key.SubjectId == Id(10));
        var claimed = f.Source with { Candidate = f.Source.Candidate with
            { InvariantClaims = [new(resource.Key, 0, 0, 1)] } };
        Assert.Equal(CampaignSelectedShippingPhaseReason.InvariantClaimsUnproved, f.Run(f.Evidence, source: claimed).Reason);

        var awarded = Stage([Shipping("free")]);
        claimed = awarded.Source with { Candidate = awarded.Source.Candidate with
            { InvariantClaims = [new(resource.Key, 0, 0, 1)] } };
        Assert.NotNull(awarded.Run(awarded.Evidence, source: claimed).Preview);
        var digital = Stage([Shipping("free")], Selection() with { NonShippablePaidLineIds = [Id(1), Id(2)] });
        var noShipment = digital.Run(digital.Evidence).Preview!;
        Assert.Empty(noShipment.Groups);
        Assert.Equal(0L, noShipment.OriginalShippingMinor);
        Assert.Empty(Assert.Single(noShipment.Shipping).ShipmentSlices);
    }

    [Fact]
    public void Selected_shipping_multiple_benefits_require_disjoint_group_read_scopes()
    {
        var same = Stage([Shipping("percentage"), Shipping("free") with { BenefitId = Id(801) }]);
        Assert.Equal(CampaignSelectedShippingPhaseReason.SharedShipmentOrderUnproved, same.Run(same.Evidence).Reason);
        Assert.Null(same.Run(same.Evidence).Preview);
        var disjoint = Stage([Shipping("percentage", "selected", ["post"]),
            Shipping("free", "selected", ["express"]) with { BenefitId = Id(801) }],
            matched: [Id(1), Id(2)], secondSeller: false);
        var p = disjoint.Run(disjoint.Evidence).Preview!;
        Assert.Equal(150000L, p.RemainingShippingMinor);
        Assert.Equal(2, p.Shipping.Count);
        Assert.Equal(2, p.Shipping.SelectMany(x => x.ShipmentSlices).Select(x => x.Key).Distinct().Count());
        var partial = Stage([Shipping("free")], Selection(Group(10, 300000, Seller, "post", 1, 2))
            with { NonShippablePaidLineIds = [] }, secondSeller: false);
        Assert.Equal(CampaignSelectedShippingPhaseReason.ShippingCalculationUnproved, partial.Run(partial.Evidence).Reason);
    }

    private static BenefitInput Points(Guid id) => Benefit("loyalty_points") with
    {
        BenefitId = id, LoyaltyVersion = 2, LoyaltyAwardMode = "per_spend_increment",
        LoyaltyIncrementMinor = 500000, LoyaltyPointsPerIncrement = 3
    };

    private static (ShippingFixture Fixture, CampaignSelectedDeferredOwnerEvidence Evidence) Deferred(ShippingFixture f)
    {
        var bindings = f.Source.Terms.Document.Benefits.Where(b => CampaignRewardCreditPolicy.Supports(b)
            || CampaignRewardLoyaltyPolicy.Supports(b)).Select((b, i) =>
            new CampaignSelectedDeferredGrantBinding(b.BenefitId,
                new(CampaignCompositionResourceKind.GrantDimension, Seller, Id(10000 + i),
                    Dimension: CampaignRewardCreditPolicy.Supports(b) ? CampaignPlanDimension.DeferredCredit : CampaignPlanDimension.LoyaltyPoints),
                "TEST-ONLY-DEFERRED-" + i)).ToArray();
        f = f with { Authority = f.Authority with { Resources = f.Authority.Resources.Concat(bindings.Select(b =>
            new CampaignCompositionResourceAuthority(b.Key, 0, 1, b.ProofReference, []))).ToArray() } };
        var c = f.Source.Candidate;
        return (f, new(c.Id, c.CommercialRevision, c.TermsFingerprint, f.Source.PayloadHash!, f.Basis.Scope,
            f.Basis.CartId, f.Basis.CartVersion, At, f.Basis.Money.Currency, f.Authority.BaselineFingerprint,
            f.Policy.Identity, 1, true, bindings));
    }

    private static CampaignSelectedDeferredPhaseResult RunDeferred(ShippingFixture f, params CampaignSelectedDeferredOwnerEvidence[] evidence) =>
        CampaignSelectedDeferredPhase.Calculate(f.Basis, f.Authority, [f.Source], f.Policy, [], f.Evidence,
            evidence, StageBudget(), default);

    [Fact]
    public void Selected_cashback_and_points_share_actual_net_without_changing_direct_payable()
    {
        var cash = Benefit("percentage_off") with { BenefitId = Id(801), PercentageBps = 1000 };
        var credit = Credit() with { BenefitId = Id(802) };
        var points = Points(Id(803));
        var (f, proof) = Deferred(Stage([Shipping("percentage"), cash, credit, points]));
        var result = RunDeferred(f, proof);
        Assert.Equal(CampaignSelectedDeferredPhaseStatus.Prepared, result.Status);
        var p = result.Preview!;
        Assert.Equal(10150000L, p.ShippingPhase.RemainingDirectPayableMinor);
        var c = p.Deferred.Single(d => d.Id.BenefitId == credit.BenefitId);
        Assert.Equal(4500000L, c.Net.NetMinor);
        Assert.Equal(500000L, c.Net.DirectDiscountMinor);
        Assert.Equal(450000L, c.Credit!.AwardMinor);
        Assert.Equal(450000L, c.Credit.Demand.RequestedMinor);
        Assert.Equal("days", c.Credit.Demand.ExpiryKind);
        Assert.Equal(30, c.Credit.Demand.ExpiryDays);
        Assert.Null(c.Credit.OrderCapAllowanceMinor);
        Assert.Single(c.GrantSlices);
        var l = p.Deferred.Single(d => d.Id.BenefitId == points.BenefitId);
        Assert.Equal(27L, l.Loyalty!.AwardPoints);
        Assert.Equal(9L, l.Loyalty.CompletedIncrements);
        Assert.Equal(CampaignRewardLoyaltyFundingStatus.OwnerValuationUnproved, l.Loyalty.FundingStatus);
        Assert.Same(c.Net, l.Net);
        var receipt = Assert.Single(p.OrderCaps);
        Assert.Equal(1100000L, receipt.AwardedMinor); // 500k merchandise + 150k shipping + 450k credit
        Assert.Equal(3, receipt.Allowances.Count);
        Assert.False(receipt.CreditRecalculated);
        Assert.Null(RunDeferred(f).Preview);
        Assert.Null(RunDeferred(f, proof with { PayloadHash = new string('e', 64) }).Preview);
        Assert.Null(RunDeferred(f, proof with { GrantBindingsComplete = false }).Preview);
        Assert.Equal(CampaignSelectedDeferredPhaseReason.GrantResourceUnproved,
            RunDeferred(f, proof with { GrantBindings = [proof.GrantBindings[0]] }).Reason);
    }

    [Fact]
    public void Selected_order_cap_recalculates_only_single_percentage_credit_under_explicit_approval()
    {
        var cash = Benefit("percentage_off") with { BenefitId = Id(801), PercentageBps = 1000 };
        var credit = Credit() with { BenefitId = Id(802) };
        var points = Points(Id(803));
        var (blocked, blockedProof) = Deferred(Stage([Shipping("percentage"), cash, credit, points], orderCap: 1000000));
        Assert.Equal(CampaignSelectedDeferredPhaseReason.OrderCapRecalculationUnproved,
            RunDeferred(blocked, blockedProof).Reason);
        var (f, proof) = Deferred(Stage([Shipping("percentage"), cash, credit, points], orderCap: 1000000, creditCapApproved: true));
        Assert.NotEqual(blocked.Policy.Fingerprint, f.Policy.Fingerprint);
        var result = RunDeferred(f, proof);
        Assert.Equal(CampaignSelectedDeferredPhaseStatus.Prepared, result.Status);
        var p = result.Preview!;
        var c = p.Deferred.Single(d => d.Credit is not null).Credit!;
        Assert.Equal(450000L, c.Demand.RequestedMinor);
        Assert.Equal(350000L, c.AwardMinor);
        Assert.Equal(350000L, c.OrderCapAllowanceMinor);
        Assert.Equal(27L, p.Deferred.Single(d => d.Loyalty is not null).Loyalty!.AwardPoints);
        Assert.Equal(10150000L, p.ShippingPhase.RemainingDirectPayableMinor);
        var cap = Assert.Single(p.OrderCaps);
        Assert.True(cap.CreditRecalculated);
        Assert.Equal(1100000L, cap.RequestedMinor);
        Assert.Equal(1000000L, cap.AwardedMinor);

        var (zero, zeroProof) = Deferred(Stage([Shipping("percentage"), cash, credit], orderCap: 650000, creditCapApproved: true));
        var zeroPreview = RunDeferred(zero, zeroProof).Preview!;
        Assert.Equal(0L, Assert.Single(zeroPreview.Deferred).Credit!.AwardMinor);
        Assert.Empty(zeroPreview.Deferred[0].GrantSlices);
    }

    [Fact]
    public void Aggregate_cap_never_pretruncates_protected_shipping_or_credit_and_never_guesses_credit_priority()
    {
        var f = Stage([Shipping("free")], orderCap: 100000, creditCapApproved: true);
        Assert.Equal(300000L, Assert.Single(f.Run(f.Evidence).Preview!.Shipping).Proposal.Calculation!.DiscountMinor);
        Assert.Equal(CampaignSelectedDeferredPhaseReason.OrderCapRecalculationUnproved, RunDeferred(f).Reason);
        var fixedCredit = Credit("fixed") with { BenefitId = Id(802) };
        var (fixedCase, fixedProof) = Deferred(Stage([Shipping("percentage"), fixedCredit], orderCap: 200000, creditCapApproved: true));
        Assert.Null(RunDeferred(fixedCase, fixedProof).Preview);
        var a = Credit() with { BenefitId = Id(802) };
        var b = Credit() with { BenefitId = Id(803) };
        var (multiple, multipleProof) = Deferred(Stage([Shipping("percentage"), a, b], orderCap: 1000000, creditCapApproved: true));
        Assert.Equal(CampaignSelectedDeferredPhaseReason.OrderCapRecalculationUnproved, RunDeferred(multiple, multipleProof).Reason);
        var (within, withinProof) = Deferred(Stage([Shipping("percentage"), a, b], orderCap: 1200000));
        Assert.Equal(1150000L, Assert.Single(RunDeferred(within, withinProof).Preview!.OrderCaps).AwardedMinor);
        var shared = withinProof with { GrantBindings = [withinProof.GrantBindings[0],
            withinProof.GrantBindings[1] with { Key = withinProof.GrantBindings[0].Key, ProofReference = withinProof.GrantBindings[0].ProofReference }] };
        Assert.Equal(CampaignSelectedDeferredPhaseReason.GrantResourceUnproved, RunDeferred(within, shared).Reason);
    }

    [Fact]
    public void Explicit_direct_cap_replay_reprices_goods_shipping_credit_and_points_from_original_baseline()
    {
        var cash = Benefit("percentage_off") with { BenefitId = Id(801), PercentageBps = 1000 };
        var credit = Credit() with { BenefitId = Id(802) };
        var points = Points(Id(803)) with { LoyaltyIncrementMinor = 100000 };
        var (blocked, bp) = Deferred(Stage([cash, Shipping("percentage"), credit, points], orderCap: 200000));
        Assert.Null(RunDeferred(blocked, bp).Preview);
        var (f, proof) = Deferred(Stage([cash, Shipping("percentage"), credit, points], orderCap: 200000, directCapApproved: true));
        Assert.NotEqual(blocked.Policy.Fingerprint, f.Policy.Fingerprint);
        var result = RunDeferred(f, proof);
        Assert.Equal(CampaignSelectedDeferredPhaseStatus.Prepared, result.Status);
        var p = result.Preview!;
        Assert.Equal(9800000L, p.ShippingPhase.GiftPhase.Merchandise.RemainingMinor);
        Assert.Equal(800000L, p.ShippingPhase.RemainingShippingMinor);
        Assert.Equal(10600000L, p.ShippingPhase.RemainingDirectPayableMinor);
        Assert.Empty(Assert.Single(p.ShippingPhase.Shipping).ShipmentSlices);
        var goods = Assert.Single(p.ShippingPhase.GiftPhase.Merchandise.Steps);
        Assert.Equal(200000L, goods.DiscountMinor);
        Assert.Equal(1L, Assert.Single(goods.QuantitySlices).QuantityScaled);
        var c = p.Deferred.Single(d => d.Credit is not null);
        Assert.Equal(4800000L, c.Net.NetMinor);
        Assert.Equal(480000L, c.Credit!.Demand.RequestedMinor);
        Assert.Equal(0L, c.Credit.AwardMinor);
        Assert.Empty(c.GrantSlices);
        Assert.Equal(144L, p.Deferred.Single(d => d.Loyalty is not null).Loyalty!.AwardPoints);
        var cap = Assert.Single(p.OrderCaps);
        Assert.True(cap.DirectRecalculated);
        Assert.True(cap.CreditRecalculated);
        Assert.Equal(1100000L, cap.RequestedMinor);
        Assert.Equal(200000L, cap.AwardedMinor);
        Assert.Equal(200000L, cap.FinalAwards!.Sum(a => a.RequestedMinor));
    }

    [Fact]
    public void Direct_cap_replay_reallocates_shipping_and_percentage_tier_but_never_fixed_or_ambiguous_order()
    {
        var ship = Stage([Shipping("percentage")], orderCap: 100000, directCapApproved: true);
        var shipping = RunDeferred(ship).Preview!;
        Assert.Equal(100000L, Assert.Single(shipping.ShippingPhase.Shipping).Proposal.Calculation!.DiscountMinor);
        Assert.Equal(700000L, shipping.ShippingPhase.RemainingShippingMinor);
        var tier = Benefit("percentage_off") with { Form = "tiered", Family = null, ReceiptMode = null,
            TierBasis = "spend", TierMode = "final", Tiers = [new(Id(11001), "spend", null, null, 1, 10000000,
                [new(Id(11002), "percentage", 1000, null)], [], [])] };
        var t = Stage([tier], orderCap: 200000, directCapApproved: true, tierApproved: true);
        var result = RunDeferred(t);
        Assert.Equal(CampaignSelectedDeferredPhaseStatus.Prepared, result.Status);
        var step = Assert.Single(result.Preview!.ShippingPhase.GiftPhase.Merchandise.Steps);
        Assert.Equal(200000L, step.DiscountMinor);
        Assert.Equal(200000L, Assert.Single(step.Tier!.Calculation!.ComponentLines).Minor);
        var cash = Benefit("percentage_off") with { BenefitId = Id(801), PercentageBps = 1000 };
        var blocked = Stage([cash, Shipping("free")], orderCap: 200000, directCapApproved: true);
        Assert.Equal(CampaignSelectedDeferredPhaseReason.OrderCapRecalculationUnproved, RunDeferred(blocked).Reason);
        var ambiguous = Stage([Shipping("percentage", "selected", ["post"]),
            Shipping("percentage", "selected", ["express"]) with { BenefitId = Id(801) }],
            matched: [Id(1), Id(2)], secondSeller: false, orderCap: 100000, directCapApproved: true);
        Assert.Equal(CampaignSelectedDeferredPhaseReason.OrderCapRecalculationUnproved, RunDeferred(ambiguous).Reason);
    }

    private static (ShippingFixture Fixture, CampaignSelectedFundingOwnerEvidence Proof) Fund(ShippingFixture f,
        long? budgetCap = null, long? sellerCap = null, long? sellerException = null)
    {
        // SingleStore uses the approved store/platform funding role, not marketplace seller funding.
        var role = f.Basis.Scope.Edition == ToobaEdition.Marketplace ? "seller" : "platform";
        var plan = new FundingPlanInput(Id(18001), "campaign_default", null, role,
            [new(Id(18002), role, null, null)]);
        var terms = f.Source.Terms;
        var limits = terms.Document.Limits! with
        {
            BudgetMode = budgetCap.HasValue ? "limited" : "unlimited",
            BudgetCapMinor = budgetCap,
            FunderLimits = sellerException.HasValue
                ? [new(Id(18003), "seller", null, sellerCap), new(Id(18004), "seller", Seller, sellerException)]
                : sellerCap.HasValue ? [new(Id(18003), "seller", null, sellerCap)] : []
        };
        f = f with { Source = f.Source with { Terms = terms with
            { Document = terms.Document with { FundingPlans = [plan], Limits = limits } } } };
        var c = f.Source.Candidate;
        var proof = new CampaignSelectedFundingOwnerEvidence(c.Id, c.CommercialRevision, c.TermsFingerprint,
            f.Source.PayloadHash!, f.Basis.Scope, f.Basis.CartId, f.Basis.CartVersion, f.Basis.EvaluatedAt, f.Basis.Money.Currency,
            f.Authority.BaselineFingerprint, f.Policy.Identity, 1,
            c.Gates!.Decisions.Single(g => g.GateId == "GATE-BUDGET-FUNDING-RESIDUAL-REFUND").ProofReference!, []);
        return (f, proof);
    }

    private static CampaignSelectedCostPhaseResult Cost(ShippingFixture f, CampaignSelectedFundingOwnerEvidence proof,
        params CampaignSelectedDeferredOwnerEvidence[] deferred) =>
        CampaignSelectedCostPhase.Calculate(f.Basis, f.Authority, [f.Source], f.Policy, [], f.Evidence, deferred, [proof],
            StageBudget(), default);

    [Fact]
    public void Actual_selected_cost_and_funding_combines_all_benefits_once_per_provider()
    {
        var cash = Benefit("percentage_off") with { BenefitId = Id(801), PercentageBps = 1000 };
        var credit = Credit() with { BenefitId = Id(802) };
        var (stage, deferred) = Deferred(Stage([Shipping("percentage"), cash, credit]));
        var (f, proof) = Fund(stage, budgetCap: 1100000, sellerCap: 1000000, sellerException: 1100000);
        var result = Cost(f, proof, deferred);
        Assert.Equal(CampaignSelectedCostPhaseStatus.Prepared, result.Status);
        var p = result.Preview!;
        Assert.Equal(1100000L, p.TotalCostMinor);
        var campaign = Assert.Single(p.Campaigns);
        Assert.Equal(1100000L, campaign.TotalCostMinor);
        var provider = Assert.Single(campaign.Funders);
        Assert.Equal(Seller, provider.ProviderPartyId);
        Assert.Equal(1100000L, provider.Minor);
        Assert.Equal(Id(18004), provider.AuthoredLimit.LimitId);
        Assert.Equal(3, campaign.Benefits.Count);
        Assert.Equal(1100000L, campaign.Benefits.SelectMany(b => b.Funding.Shares).Sum(s => s.Minor));
        var direct = campaign.Benefits.Single(b => b.Cost.Id.BenefitId == cash.BenefitId);
        Assert.Equal(500000L, direct.Cost.Vector.MerchandiseMinor);
        Assert.Equal(Id(1), Assert.Single(direct.Cost.Portions).LineId);
        var shipment = campaign.Benefits.Single(b => b.Cost.Id.BenefitId == Id(800));
        Assert.Equal(Id(10), Assert.Single(shipment.Cost.Portions).Shipping!.GroupId);
        Assert.Equal(450000L, campaign.Benefits.Single(b => b.Cost.Id.BenefitId == credit.BenefitId).Cost.Vector.DeferredCreditMinor);
        var (budget, budgetProof) = Fund(stage, budgetCap: 1000000);
        Assert.Equal(CampaignSelectedCostPhaseReason.AuthoredBudgetExceeded, Cost(budget, budgetProof, deferred).Reason);
        var (funder, funderProof) = Fund(stage, sellerCap: 1000000);
        Assert.Equal(CampaignSelectedCostPhaseReason.AuthoredFunderLimitExceeded, Cost(funder, funderProof, deferred).Reason);
        Assert.Null(Cost(f, proof with { FundingProofReference = "STALE" }, deferred).Preview);
    }

    [Fact]
    public void Selected_funding_after_replay_keeps_tier_component_attribution_and_unknown_point_value_blocks()
    {
        var tier = Benefit("percentage_off") with { Form = "tiered", Family = null, ReceiptMode = null,
            TierBasis = "spend", TierMode = "final", Tiers = [new(Id(11001), "spend", null, null, 1, 10000000,
                [new(Id(11002), "percentage", 1000, null)], [], [])] };
        var (f, proof) = Fund(Stage([tier], orderCap: 200000, directCapApproved: true, tierApproved: true));
        var result = Cost(f, proof);
        Assert.Equal(CampaignSelectedCostPhaseStatus.Prepared, result.Status);
        var p = result.Preview!;
        Assert.Equal(200000L, p.TotalCostMinor);
        var row = Assert.Single(Assert.Single(Assert.Single(p.Campaigns).Benefits).Cost.Portions);
        Assert.Equal(Id(11001), row.TierId);
        Assert.Equal(Id(11002), row.ComponentId);
        Assert.Equal(200000L, row.Minor);
        var (stage, deferred) = Deferred(Stage([Points(Id(803))]));
        var (points, pointProof) = Fund(stage);
        Assert.Equal(CampaignSelectedCostPhaseReason.PointsValuationUnproved, Cost(points, pointProof, deferred).Reason);
        Assert.Null(Cost(points, pointProof, deferred).Preview);
    }
}
