using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Tax.Contracts.Dtos;
using Tooba.Tax.Contracts.Ports;
using Tooba.Tax.Domain.Aggregates;
using Tooba.Tax.Domain.Enums;
using Tooba.Tax.Domain.Policies;
using Xunit;

namespace Tooba.Tax.Tests.Domain;

public sealed class TaxCheckoutEvidenceTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TaxEvidenceScope Scope = new("fixture", ToobaEdition.Marketplace, null);
    private static readonly string Hash = new('a', 64);

    private static TaxCheckoutBasisSlice Paid(long net = 100) =>
        new(TaxCheckoutSliceKind.PaidLine, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            null, null, null, null, "fixture-line", net + 50, 50, net);

    private static TaxCheckoutBasisSlice Ship() =>
        new(TaxCheckoutSliceKind.ShipmentGroup, Guid.NewGuid(), Guid.NewGuid(), null, null, null, null, null, null,
            "fixture-shipment-capture", 60, 10, 50);

    private static TaxCheckoutBasisSlice Gift(Guid rowId, Guid commitment, Guid seller, long cost) =>
        new(TaxCheckoutSliceKind.GiftComponent, rowId, seller, Guid.NewGuid(), null, commitment, Guid.NewGuid(),
            2, 0, "fixture-gift-component", 0, 0, 0, 100, cost, "fixture-original-cost-allocation");

    private static TaxCheckoutEvidenceRequest Source(params TaxCheckoutBasisSlice[] rows) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, Hash, new string('b', 64),
            "TEST-JURISDICTION", "TEST", "IRR", 0, At, At.AddMinutes(5), TaxCheckoutFundingPresence.ThirdParty, true, rows);

    private static TaxCheckoutPolicySnapshot Policy(TaxCheckoutEvidenceRequest r) =>
        new(Guid.NewGuid(), 1, "TEST-ONLY-APPROVAL", Scope, r.StoreId, r.Jurisdiction, r.Market, r.Currency, r.CurrencyScale,
            QuantityRoundingMode.Nearest, At.AddDays(-2), At.AddDays(-1), At.AddDays(1),
            TaxCheckoutFundingTreatment.NetAfterAllDiscounts, TaxCheckoutShipmentTreatment.NetCharge, Guid.NewGuid(),
            TaxCheckoutGiftTreatment.AllocatedEconomicCost, TaxHistoricalAdjustmentMode.CumulativeProportional, QuantityRoundingMode.Nearest);

    private static TaxRule Rule(TaxCheckoutEvidenceRequest r, Guid category, TaxRuleKind kind = TaxRuleKind.Percentage,
        decimal rate = .10m)
    {
        var rule = TaxRule.Create(Guid.NewGuid(), r.Jurisdiction, r.Market, category, kind, rate,
            At.AddDays(-3), At.AddDays(3), 10, TaxOverridePolicy.Disabled, At.AddDays(-4));
        rule.Activate(At.AddDays(-2));
        return rule;
    }

    private static TaxCheckoutSliceEvidence Capture(TaxCheckoutEvidenceRequest r, TaxCheckoutPolicySnapshot p,
        TaxCheckoutBasisSlice slice, TaxRule rule)
    {
        var basis = TaxCheckoutEvidencePolicy.TaxableBasis(p, r.FundingPresence, slice)!.Value;
        var rate = rule.Rate;
        var tax = TaxRounding.Round(basis * rate, r.Currency, p.RoundingMode!.Value);
        var outcome = rule.Kind == TaxRuleKind.Exempt ? TaxOutcome.Exempt
            : rule.Kind == TaxRuleKind.ZeroRated ? TaxOutcome.ZeroRated : TaxOutcome.Taxable;
        var result = new TaxCalculationResult(outcome, basis, rate, tax, basis + tax, r.Currency,
            rule.RuleId, rule.CategoryId, r.At);
        return Assert.IsType<TaxCheckoutSliceEvidence>(
            TaxCheckoutEvidencePolicy.CaptureSlice(r, Scope, p, slice, rule.CategoryId, rule, result));
    }

    [Fact]
    public void Complete_checkout_uses_original_net_goods_group_charge_and_separate_gift_economic_tax()
    {
        var row = Guid.NewGuid(); var commitment = Guid.NewGuid(); var seller = Guid.NewGuid();
        var r = TaxCheckoutEvidencePolicy.FreezeRequest(Source(Paid(), Ship(), Gift(row, commitment, seller, 40),
            Gift(row, commitment, seller, 60)))!;
        var p = Policy(r);
        var rules = r.Slices.Select(s => Rule(r, s.Kind == TaxCheckoutSliceKind.ShipmentGroup
            ? p.ShippingCategoryId!.Value : Guid.NewGuid())).ToArray();
        var slices = r.Slices.Select((s, i) => Capture(r, p, s, rules[i])).ToArray();
        var original = Assert.IsType<TaxCheckoutEvidence>(TaxCheckoutEvidencePolicy.CaptureCheckout(r, Scope, p, slices));
        Assert.Equal(15L, original.CustomerTaxMinor);
        Assert.Equal(10L, original.GiftEconomicTaxMinor);
        Assert.Null(TaxCheckoutEvidencePolicy.CaptureCheckout(r, Scope, p, slices.Take(3).ToArray()));
        Assert.Null(TaxCheckoutEvidencePolicy.CaptureCheckout(r, Scope, p, slices.Reverse().ToArray()));
        var roundtrip = JsonSerializer.Deserialize<TaxCheckoutEvidence>(JsonSerializer.Serialize(original));
        Assert.True(TaxCheckoutEvidencePolicy.VerifyFrozen(roundtrip, original.EvidenceFingerprint));
        rules[0].ChangeRate(.25m, At.AddSeconds(1));
        Assert.True(TaxCheckoutEvidencePolicy.VerifyFrozen(roundtrip, original.EvidenceFingerprint));
        Assert.False(TaxCheckoutEvidencePolicy.VerifyFrozen(original with { CustomerTaxMinor = 16 }, original.EvidenceFingerprint));
        Assert.False(TaxCheckoutEvidencePolicy.VerifyFrozen(original with { Policy = p with { Version = 2 } }, original.EvidenceFingerprint));
    }

    [Fact]
    public void Missing_or_unapproved_policy_and_incomplete_gift_component_cost_do_not_become_zero_tax()
    {
        var row = Guid.NewGuid(); var commitment = Guid.NewGuid(); var supplier = Guid.NewGuid();
        var gift = Gift(row, commitment, supplier, 40);
        Assert.Null(TaxCheckoutEvidencePolicy.FreezeRequest(Source(Paid(), gift)));
        var good = TaxCheckoutEvidencePolicy.FreezeRequest(Source(Paid(), gift, Gift(row, commitment, supplier, 60)))!;
        var p = Policy(good);
        Assert.False(TaxCheckoutEvidencePolicy.MatchesPolicy(p with { ApprovalReference = "" }, Scope, good));
        Assert.False(TaxCheckoutEvidencePolicy.MatchesPolicy(p with { Scope = Scope with { DeploymentId = "other" } }, Scope, good));
        Assert.False(TaxCheckoutEvidencePolicy.MatchesPolicy(p with { Funding = TaxCheckoutFundingTreatment.Unknown }, Scope, good));
        Assert.Null(TaxCheckoutEvidencePolicy.TaxableBasis(p with { Funding = TaxCheckoutFundingTreatment.Deny },
            good.FundingPresence, good.Slices[0]));
        Assert.Null(TaxCheckoutEvidencePolicy.TaxableBasis(p with { Gifts = TaxCheckoutGiftTreatment.Deny },
            good.FundingPresence, gift));
        var zeroPolicy = p with { Gifts = TaxCheckoutGiftTreatment.ZeroConsideration };
        var exempt = Capture(good, zeroPolicy, gift, Rule(good, Guid.NewGuid(), TaxRuleKind.Exempt, 0m));
        Assert.Equal(TaxOutcome.Exempt, exempt.Rule.Outcome);
        Assert.Equal(0L, exempt.TaxMinor);
        var taxableZero = Capture(good, zeroPolicy, gift, Rule(good, Guid.NewGuid()));
        Assert.Equal(TaxOutcome.Taxable, taxableZero.Rule.Outcome); // zero actual basis is not exemption
    }

    [Fact]
    public void Scoped_policy_selection_never_invents_a_default_or_picks_an_overlapping_winner()
    {
        var r = Source(Paid());
        var p = Policy(r);
        Assert.Null(TaxCheckoutEvidencePolicy.SelectPolicy([], Scope, r, At));
        Assert.Equal(p, TaxCheckoutEvidencePolicy.SelectPolicy([p], Scope, r, At));
        Assert.Null(TaxCheckoutEvidencePolicy.SelectPolicy([p, p with { Version = 2 }], Scope, r, At));
        Assert.Null(TaxCheckoutEvidencePolicy.SelectPolicy([p, p with { Funding = TaxCheckoutFundingTreatment.Unknown, Version = 2 }],
            Scope, r, At));
        Assert.Null(TaxCheckoutEvidencePolicy.SelectPolicy([p], Scope, r with { StoreId = Guid.NewGuid() }, At));
        Assert.Null(TaxCheckoutEvidencePolicy.SelectPolicy([p], Scope, r, r.AcceptedUntil));
    }

    [Fact]
    public void Historical_residual_is_cumulative_against_original_actual_tax_and_not_live_rate()
    {
        var r = TaxCheckoutEvidencePolicy.FreezeRequest(Source(Paid(7)))!;
        var p = Policy(r);
        var line = Assert.Single(r.Slices);
        var rule = Rule(r, Guid.NewGuid(), rate: .40m);
        var original = Assert.IsType<TaxCheckoutEvidence>(TaxCheckoutEvidencePolicy.CaptureCheckout(r, Scope, p,
            [Capture(r, p, line, rule)]));
        var first = new TaxHistoricalAdjustmentRequest(original, original.EvidenceFingerprint,
            line.Kind, line.SubjectId, line.OfferId, Guid.NewGuid(), 0, 0, 2);
        var a = Assert.IsType<TaxHistoricalAdjustmentResult>(TaxCheckoutEvidencePolicy.Adjust(first));
        Assert.Equal(1L, a.TaxMinor);
        var second = first with { OccurrenceId = Guid.NewGuid(), PreviousBasisMinor = 2, PreviousTaxMinor = 1, ProposedBasisMinor = 2 };
        var b = Assert.IsType<TaxHistoricalAdjustmentResult>(TaxCheckoutEvidencePolicy.Adjust(second));
        Assert.Equal(1L, b.TaxMinor);
        rule.ChangeRate(.95m, At.AddSeconds(10));
        var last = first with { OccurrenceId = Guid.NewGuid(), PreviousBasisMinor = 4, PreviousTaxMinor = 2, ProposedBasisMinor = 3 };
        var c = Assert.IsType<TaxHistoricalAdjustmentResult>(TaxCheckoutEvidencePolicy.Adjust(last));
        Assert.Equal(3L, c.CumulativeTaxMinor);
        Assert.Equal(original.CustomerTaxMinor, a.TaxMinor + b.TaxMinor + c.TaxMinor);
        Assert.Null(TaxCheckoutEvidencePolicy.Adjust(last with { ProposedBasisMinor = 4 }));
        Assert.Null(TaxCheckoutEvidencePolicy.Adjust(last with { PreviousTaxMinor = 1 }));
        Assert.Null(TaxCheckoutEvidencePolicy.Adjust(last with { ExpectedFingerprint = new string('c', 64) }));
    }
}
