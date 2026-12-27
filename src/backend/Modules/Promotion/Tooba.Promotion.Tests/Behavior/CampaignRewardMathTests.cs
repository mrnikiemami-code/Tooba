using System.Numerics;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignRewardMathTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static CampaignRewardFraction Fraction(long n, long d = 1)
    {
        Assert.True(CampaignRewardFraction.TryCreate(n, d, out var fraction));
        return fraction;
    }

    [Fact]
    public void Money_and_quantity_keep_exact_independent_scales_and_reject_invalid_inputs()
    {
        Assert.True(CampaignRewardCurrency.TryCreate("IRR", 0, out var irr));
        Assert.True(CampaignRewardCurrency.TryCreate("USD", 2, out var usd));
        Assert.False(CampaignRewardCurrency.TryCreate(" usd", 2, out _));
        Assert.False(CampaignRewardCurrency.TryCreate("USD", 5, out _));
        Assert.False(CampaignRewardMoney.TryFromMajor(irr, 1.5m, out _));
        Assert.True(CampaignRewardMoney.TryFromMajor(usd, 1.23m, out var money));
        Assert.Equal(123L, money.Minor);
        Assert.False(CampaignRewardMoney.TryFromMajor(usd, 1.234m, out _));
        Assert.False(CampaignRewardMoney.TryCreate(usd, CampaignRewardMath.MaximumMinor + 1, out _));
        Assert.True(CampaignRewardMoney.TryCreate(irr, 123, out var other));
        Assert.False(money.TryAdd(other, out _));
        Assert.False(CampaignRewardMath.TryAddMinor(CampaignRewardMath.MaximumMinor, 1, out _));
        Assert.False(CampaignRewardMath.TrySubtractMinor(1, 2, out _));
        Assert.True(CampaignRewardMath.TryQuantity(2.500001m, 6, 0.000001m, false, false, out var qty));
        Assert.Equal(2500001L, qty);
        Assert.False(CampaignRewardMath.TryQuantity(2.500001m, 6, 0.01m, false, false, out _));
        Assert.False(CampaignRewardMath.TryQuantity(1.5m, 0, null, true, false, out _));
        Assert.True(CampaignRewardMath.TryQuantity(0m, 6, null, false, true, out var zero));
        Assert.Equal(0L, zero);
    }

    [Fact]
    public void Rational_consumption_and_percentage_round_once_and_never_saturate()
    {
        Assert.True(CampaignRewardMath.TryConsumed(5, 1, 3, out var partial));
        Assert.True(partial.TryMultiply(Fraction(1, 2), out var half));
        Assert.True(CampaignRewardMath.TryRoundAward(half, out var award));
        Assert.Equal(1L, award);
        Assert.True(CampaignRewardMath.TryPercentage(1, 5000, out award));
        Assert.Equal(1L, award);
        Assert.True(CampaignRewardMath.TryPercentage(CampaignRewardMath.MaximumMinor, 10000, out award));
        Assert.Equal(CampaignRewardMath.MaximumMinor, award);
        Assert.False(CampaignRewardMath.TryPercentage(10, 10001, out _));
        Assert.True(CampaignRewardMath.TryExtended(3, 5, 1, out var exact));
        Assert.True(CampaignRewardMath.TryRoundOwnerBase(exact, QuantityRoundingMode.Floor, out award));
        Assert.Equal(1L, award);
        Assert.True(CampaignRewardMath.TryRoundOwnerBase(exact, QuantityRoundingMode.Ceiling, out award));
        Assert.Equal(2L, award);
        Assert.False(CampaignRewardMath.TryRoundAward(default, out _));
        Assert.False(CampaignRewardMath.TryRoundAward(Fraction(CampaignRewardMath.MaximumMinor + 1), out _));
        Assert.False(CampaignRewardFraction.TryCreate(BigInteger.One, BigInteger.One << 4096, out _));
    }

    [Fact]
    public void Capped_allocation_redistributes_and_preserves_stable_ties_and_zero_rows()
    {
        CampaignRewardAllocationInput[] rows =
        [
            new(Id(3), 10, Fraction(1)),
            new(Id(1), 1, Fraction(10)),
            new(Id(2), 10, Fraction(1)),
            new(Id(4), 100, Fraction(0)),
        ];
        Assert.True(CampaignRewardAllocator.TryAllocate(8, rows, out var result));
        Assert.Equal(new long[] { 1, 4, 3, 0 }, result.Select(r => r.Minor).ToArray());
        Assert.True(CampaignRewardAllocator.TryAllocate(8, rows.Reverse().ToArray(), out var reversed));
        Assert.Equal(result.ToArray(), reversed.ToArray());
        Assert.False(CampaignRewardAllocator.TryAllocate(22, rows, out var invalid));
        Assert.Empty(invalid);
        Assert.False(CampaignRewardAllocator.TryAllocate(1, new[] { rows[0], rows[0] }, out _));
    }

    [Fact]
    public void Fractional_weights_and_funding_use_exact_independent_tie_order()
    {
        CampaignRewardAllocationInput[] rows =
        [
            new(Id(1), 10, Fraction(1, 6)),
            new(Id(2), 10, Fraction(1, 3)),
            new(Id(3), 10, Fraction(1, 2)),
        ];
        Assert.True(CampaignRewardAllocator.TryAllocate(7, rows, out var weighted));
        Assert.Equal(new long[] { 1, 2, 4 }, weighted.Select(r => r.Minor).ToArray());
        CampaignRewardFundingShare[] funding = [new(Id(1), 2, 5000), new(Id(2), 1, 5000)];
        Assert.True(CampaignRewardAllocator.TryAllocateFunding(1, funding, out var shares));
        Assert.Equal(new CampaignRewardAllocation(Id(2), 1), shares[0]);
        Assert.Equal(new CampaignRewardAllocation(Id(1), 0), shares[1]);
        Assert.False(CampaignRewardAllocator.TryAllocateFunding(1, [new(Id(1), 1, 9999)], out _));
    }
    [Theory]
    [InlineData(QuantityRoundingMode.Floor, 1L)]
    [InlineData(QuantityRoundingMode.Ceiling, 2L)]
    [InlineData(QuantityRoundingMode.Nearest, 2L)]
    public void Paid_basis_groups_identical_price_and_uses_the_configured_store_rounding(
        QuantityRoundingMode mode, long expectedFractionalBase)
    {
        Assert.True(CampaignRewardCurrency.TryCreate("IRR", 0, out var currency));
        var now = new DateTimeOffset(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);
        var price = new CampaignRewardPriceFact(Id(8), "Base", "owner-v1", now, null, "IRR", null, null, false);
        var policy = new CampaignRewardQuantityFact(Id(9), 1, 0.1m, mode);
        EligibilityPurchase Purchase(int id, decimal qty) =>
            new EligibilityPurchase(Id(id), Id(5), Id(6), Id(7), Id(10), qty, 3m, 3m * qty, null, PriceId: price.PriceId)
            {
                RewardFacts = new(Id(id), policy, new(Id(5), Id(7), Id(6), true, false, null), null, price)
            };
        var split = new[] { Purchase(1, 0.5m), Purchase(2, 0.5m) };
        Assert.True(CampaignRewardPaidBasisCompiler.TryCompile(currency, mode,
            null, now, split, out var basis, out _));
        Assert.Equal(3L, basis!.TotalMinor);
        Assert.Equal(new long[] { 2, 1 }, basis.Groups.Single().Lines.Select(x => x.BaseMinor).ToArray());
        Assert.True(basis.Groups.Single().TryConsumed(5, out var consumed));
        Assert.Equal(Fraction(3, 2), consumed);
        Assert.True(CampaignRewardPaidBasisCompiler.TryCompile(currency, mode,
            null, now, [Purchase(3, 1m)], out var merged, out _));
        Assert.Equal(basis.TotalMinor, merged!.TotalMinor);
        Assert.False(CampaignRewardPaidBasisCompiler.TryCompile(currency, mode,
            null, now, [split[0]], out _, out var blocker));
        Assert.Equal("PAID_BASE_ROUNDING_UNPROVED", blocker);
        Assert.True(CampaignRewardPaidBasisCompiler.TryCompile(currency, mode,
            mode, now, [split[0]], out var proven, out _));
        Assert.Equal(expectedFractionalBase, proven!.TotalMinor);
        Assert.False(CampaignRewardPaidBasisCompiler.TryCompile(currency, mode,
            null, now, [split[0] with { MerchandiseAmount = 1m }, split[1]], out _, out _));
    }

}
