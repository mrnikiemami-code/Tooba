using System.Numerics;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Currency and scale must originate from the caller's proven registry context.
/// This value checks shape only; it never looks up or substitutes currencies.</summary>
public readonly record struct CampaignRewardCurrency
{
    /// <summary>Owner-supplied canonical currency code.</summary>
    public string? Code { get; }
    /// <summary>Owner-supplied currency decimal scale.</summary>
    public int Scale { get; }
    /// <summary>True when code and scale have a supported shape.</summary>
    public bool IsValid => Code is { Length: 3 } && Scale is >= 0 and <= 4
        && Code.All(c => c is >= 'A' and <= 'Z');

    private CampaignRewardCurrency(string code, int scale) { Code = code; Scale = scale; }

    /// <summary>Creates a supported currency value.</summary>
    public static bool TryCreate(string? code, int scale, out CampaignRewardCurrency currency)
    {
        currency = default;
        if (code is not { Length: 3 } || scale is < 0 or > 4
            || code.Any(c => c is < 'A' or > 'Z')) return false;
        currency = new(code, scale);
        return true;
    }
}

/// <summary>Nonnegative, bounded minor amount. Default has no valid currency.</summary>
public readonly record struct CampaignRewardMoney
{
    /// <summary>Currency and scale of the amount.</summary>
    public CampaignRewardCurrency Currency { get; }
    /// <summary>Nonnegative exact minor-unit amount.</summary>
    public long Minor { get; }
    /// <summary>True when currency and amount are both valid.</summary>
    public bool IsValid => Currency.IsValid && CampaignRewardMath.IsMinor(Minor);
    private CampaignRewardMoney(CampaignRewardCurrency currency, long minor) { Currency = currency; Minor = minor; }

    /// <summary>Creates a bounded amount in a valid currency.</summary>
    public static bool TryCreate(CampaignRewardCurrency currency, long minor, out CampaignRewardMoney money)
    {
        money = default;
        if (!currency.IsValid || !CampaignRewardMath.IsMinor(minor)) return false;
        money = new(currency, minor);
        return true;
    }

    /// <summary>Converts an exact major-unit amount without rounding.</summary>
    public static bool TryFromMajor(CampaignRewardCurrency currency, decimal major, out CampaignRewardMoney money)
    {
        money = default;
        return currency.IsValid && CampaignScopedPriceMatrix.TryToMinor(major, currency.Scale, out var minor)
            && TryCreate(currency, minor, out money);
    }

    /// <summary>Adds same-currency amounts within the bound.</summary>
    public bool TryAdd(CampaignRewardMoney other, out CampaignRewardMoney money)
    {
        money = default;
        return IsValid && other.IsValid && Currency == other.Currency
            && CampaignRewardMath.TryAddMinor(Minor, other.Minor, out var total)
            && TryCreate(Currency, total, out money);
    }

    /// <summary>Subtracts same-currency amounts without a negative result.</summary>
    public bool TrySubtract(CampaignRewardMoney other, out CampaignRewardMoney money)
    {
        money = default;
        return IsValid && other.IsValid && Currency == other.Currency
            && CampaignRewardMath.TrySubtractMinor(Minor, other.Minor, out var total)
            && TryCreate(Currency, total, out money);
    }
}

/// <summary>Pure reward arithmetic. Invalid and absent values never become a zero award.</summary>
public static class CampaignRewardMath
{
    /// <summary>Maximum exact integer supported by the existing wire.</summary>
    public const long MaximumMinor = CampaignScopedPriceMatrix.MaximumSafeMinor;
    /// <summary>Checks the supported nonnegative minor-unit range.</summary>
    public static bool IsMinor(long value) => value is >= 0 and <= MaximumMinor;

    /// <summary>Adds valid minor amounts without overflow.</summary>
    public static bool TryAddMinor(long left, long right, out long total)
    {
        total = 0;
        if (!IsMinor(left) || !IsMinor(right) || left > MaximumMinor - right) return false;
        total = left + right;
        return true;
    }

    /// <summary>Subtracts minor amounts without a negative result.</summary>
    public static bool TrySubtractMinor(long left, long right, out long difference)
    {
        difference = 0;
        if (!IsMinor(left) || !IsMinor(right) || right > left) return false;
        difference = left - right;
        return true;
    }

    /// <summary>Sums valid minor amounts using a bounded accumulator.</summary>
    public static bool TrySumMinor(IEnumerable<long> values, out long total)
    {
        total = 0;
        long sum = 0;
        foreach (var value in values)
        {
            if (!TryAddMinor(sum, value, out var next)) return false;
            sum = next;
        }
        total = sum;
        return true;
    }

    /// <summary>Only invoke with known owner precision/step. Null step is valid only when owner
    /// supplies a policy without a step. Bundle counts must have integer precision.</summary>
    public static bool TryQuantity(decimal quantity, int precision, decimal? step,
        bool bundle, bool allowZero, out long scaled)
    {
        scaled = 0;
        if (bundle && precision != 0 || !CampaignQuantity.TryToScaled(quantity, precision, out var q, allowZero))
            return false;
        if (step is decimal increment && (!CampaignQuantity.TryToScaled(increment, precision, out var stepScaled)
            || q % stepScaled != 0)) return false;
        scaled = q;
        return true;
    }

    /// <summary>Returns the exact scale factor for supported quantity precision.</summary>
    public static bool TryQuantityFactor(int precision, out long factor)
    {
        factor = 0;
        if (precision is < 0 or > CampaignQuantity.MaximumPrecision) return false;
        factor = 1;
        for (int i = 0; i < precision; i++) factor *= 10;
        return true;
    }

    /// <summary>Percentage award; one half-away rounding of a bounded product (Int128).</summary>
    public static bool TryPercentage(long basisMinor, int bps, out long award)
    {
        award = 0;
        if (!IsMinor(basisMinor) || bps is < 0 or > 10000) return false;
        return TryRoundBounded((Int128)basisMinor * bps, 10000, QuantityRoundingMode.Nearest, out award);
    }

    /// <summary>Exact extension in minor units, not a rounded unit approximation.</summary>
    public static bool TryExtended(long unitMinor, long scaledQuantity, int precision, out CampaignRewardFraction exact)
    {
        exact = default;
        return IsMinor(unitMinor) && IsMinor(scaledQuantity) && TryQuantityFactor(precision, out var divisor)
            && CampaignRewardFraction.TryCreate((BigInteger)unitMinor * scaledQuantity, divisor, out exact);
    }

    /// <summary>Exact part of an existing line basis. Never round the implied unit price first.</summary>
    public static bool TryConsumed(long lineMinor, long consumed, long totalQuantity, out CampaignRewardFraction exact)
    {
        exact = default;
        return IsMinor(lineMinor) && IsMinor(consumed) && IsMinor(totalQuantity)
            && totalQuantity > 0 && consumed <= totalQuantity
            && CampaignRewardFraction.TryCreate((BigInteger)lineMinor * consumed, totalQuantity, out exact);
    }

    /// <summary>Final benefit rounding is always half-away (nonnegative domain).</summary>
    public static bool TryRoundAward(CampaignRewardFraction exact, out long award) =>
        TryRoundOwnerBase(exact, QuantityRoundingMode.Nearest, out award);

    /// <summary>Quantize an unrounded base only under an established owner policy.
    /// Existing rounded owner amounts must be preserved instead.</summary>
    public static bool TryRoundOwnerBase(CampaignRewardFraction exact, QuantityRoundingMode mode, out long amount)
    {
        amount = 0;
        if (!exact.IsValid || !Enum.IsDefined(mode)) return false;
        var whole = BigInteger.DivRem(exact.Numerator, exact.Denominator, out var remainder);
        if (mode == QuantityRoundingMode.Ceiling && remainder > 0
            || mode == QuantityRoundingMode.Nearest && 2 * remainder >= exact.Denominator) whole++;
        if (whole < 0 || whole > MaximumMinor) return false;
        amount = (long)whole;
        return true;
    }

    private static bool TryRoundBounded(Int128 numerator, long denominator, QuantityRoundingMode mode, out long amount)
    {
        amount = 0;
        if (numerator < 0 || denominator <= 0 || !Enum.IsDefined(mode)) return false;
        var whole = numerator / denominator;
        var remainder = numerator % denominator;
        if (mode == QuantityRoundingMode.Ceiling && remainder > 0
            || mode == QuantityRoundingMode.Nearest && 2 * remainder >= denominator) whole++;
        if (whole > MaximumMinor) return false;
        amount = (long)whole;
        return true;
    }
}
