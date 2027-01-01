using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Tax.Contracts.Dtos;
using Tooba.Tax.Contracts.Ports;
using Tooba.Tax.Domain.Aggregates;
using Tooba.Tax.Domain.Enums;
using Tooba.Tax.Domain.Policies;
using Xunit;

namespace Tooba.Tax.Tests.Domain;

public sealed class TaxPaidLineEvidenceTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TaxEvidenceScope Scope = new("fixture", ToobaEdition.SingleStore, "tenant-one");
    private static TaxPaidLineEvidenceRequest Basis(string currency = "IRR", int scale = 0, long net = 100) =>
        new(Guid.NewGuid(), 1, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "TEST-JURISDICTION", "TEST", currency, scale, net + 50, 50, net, At, QuantityRoundingMode.Nearest);

    private static TaxRule Rule(TaxPaidLineEvidenceRequest basis, TaxRuleKind kind = TaxRuleKind.Percentage,
        decimal rate = 0.09m)
    {
        var rule = TaxRule.Create(Guid.NewGuid(), basis.Jurisdiction, basis.Market, Guid.NewGuid(),
            kind, rate, At.AddDays(-10), At.AddDays(10), 1, TaxOverridePolicy.Disabled, At.AddDays(-11));
        rule.Activate(At.AddDays(-9));
        return rule;
    }

    // Pure calculation fixture, not a real accepted order, owner approval, or database receipt.
    private static TaxCalculationResult Result(TaxPaidLineEvidenceRequest basis, TaxRule rule)
    {
        var factor = basis.CurrencyScale == 0 ? 1m : 100m;
        var net = basis.NetMinor / factor;
        var outcome = rule.Kind switch
        {
            TaxRuleKind.Exempt => TaxOutcome.Exempt,
            TaxRuleKind.ZeroRated => TaxOutcome.ZeroRated,
            _ => TaxOutcome.Taxable
        };
        var tax = TaxRounding.Round(net * rule.Rate, basis.Currency, basis.RoundingMode);
        return new(outcome, net, rule.Rate, tax, net + tax, basis.Currency, rule.RuleId, rule.CategoryId, basis.At);
    }

    [Fact]
    public void Frozen_net_line_is_deterministic_and_retains_original_version_after_rate_edit()
    {
        var b = Basis();
        var rule = Rule(b);
        var original = Assert.IsType<TaxPaidLineEvidence>(TaxPaidLineEvidencePolicy.Capture(b, Scope, rule, Result(b, rule)));
        Assert.Equal(9L, original.TaxMinor);
        Assert.Equal(109L, original.InclusiveMinor);
        Assert.Equal(original, TaxPaidLineEvidencePolicy.Capture(b, Scope, rule, Result(b, rule)));
        var roundtrip = JsonSerializer.Deserialize<TaxPaidLineEvidence>(JsonSerializer.Serialize(original));
        Assert.Equal(original, roundtrip);
        rule.ChangeRate(0.20m, At.AddSeconds(1));
        Assert.Null(TaxPaidLineEvidencePolicy.Capture(b, Scope, rule, Result(b, rule))); // no historical lookup by current row
        Assert.True(TaxPaidLineEvidencePolicy.VerifyFrozen(roundtrip, original.EvidenceFingerprint));
        var next = b with { At = At.AddSeconds(2) };
        var newer = Assert.IsType<TaxPaidLineEvidence>(TaxPaidLineEvidencePolicy.Capture(next, Scope, rule, Result(next, rule)));
        Assert.NotEqual(original.RuleFingerprint, newer.RuleFingerprint);
        Assert.Equal(20L, newer.TaxMinor);
        Assert.False(TaxPaidLineEvidencePolicy.VerifyFrozen(newer, original.EvidenceFingerprint));
    }

    [Fact]
    public void Missing_rule_is_not_exempt_and_scope_money_or_rule_tampering_denies()
    {
        var b = Basis();
        var rule = Rule(b, TaxRuleKind.Exempt, 0m);
        var result = Result(b, rule);
        var exempt = Assert.IsType<TaxPaidLineEvidence>(TaxPaidLineEvidencePolicy.Capture(b, Scope, rule, result));
        Assert.Equal(TaxOutcome.Exempt, exempt.Rule.Outcome);
        Assert.Equal(0L, exempt.TaxMinor);
        Assert.Null(TaxPaidLineEvidencePolicy.Capture(b, Scope, rule,
            result with { Outcome = TaxOutcome.NoApplicableRule, RuleId = null, CategoryId = null }));
        var zero = Rule(b, TaxRuleKind.ZeroRated, 0m);
        Assert.Equal(TaxOutcome.ZeroRated, Assert.IsType<TaxPaidLineEvidence>(
            TaxPaidLineEvidencePolicy.Capture(b, Scope, zero, Result(b, zero))).Rule.Outcome);
        Assert.False(TaxPaidLineEvidencePolicy.VerifyFrozen(exempt with { Scope = Scope with { TenantId = "tenant-two" } },
            exempt.EvidenceFingerprint));
        Assert.False(TaxPaidLineEvidencePolicy.VerifyFrozen(exempt with { TaxMinor = 1, InclusiveMinor = 101 },
            exempt.EvidenceFingerprint));
        Assert.Null(TaxPaidLineEvidencePolicy.Capture(b with { NetMinor = 99 }, Scope, rule, result));
    }

    [Fact]
    public void Native_currency_precision_and_cumulative_historical_ceiling_use_original_evidence()
    {
        var b = Basis("GBP", 2, 199);
        var rule = Rule(b);
        var original = Assert.IsType<TaxPaidLineEvidence>(TaxPaidLineEvidencePolicy.Capture(b, Scope, rule, Result(b, rule)));
        Assert.Equal(18L, original.TaxMinor);
        Assert.Equal(217L, original.InclusiveMinor);
        Assert.False(TaxPaidLineEvidencePolicy.ValidRequest(b with { CurrencyScale = 0 }));
        Assert.True(TaxPaidLineEvidencePolicy.WithinHistoricalBounds(original, original.EvidenceFingerprint, 90, 8, 109, 10));
        Assert.False(TaxPaidLineEvidencePolicy.WithinHistoricalBounds(original, original.EvidenceFingerprint, 90, 8, 110, 10));
        Assert.False(TaxPaidLineEvidencePolicy.WithinHistoricalBounds(original, original.EvidenceFingerprint, 90, 8, 109, 11));
        Assert.False(TaxPaidLineEvidencePolicy.WithinHistoricalBounds(original, null, 0, 0, 1, 1));
    }
}
