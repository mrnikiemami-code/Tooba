using System.Numerics;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Reduced, nonnegative exact rational. Default is invalid, not zero.
/// The bit bound limits adversarial denominator growth across composed calculations.</summary>
public readonly record struct CampaignRewardFraction
{
    private const int MaxBits = 4096;
    /// <summary>Gets the nonnegative numerator.</summary>
    public BigInteger Numerator { get; }
    /// <summary>Gets the positive denominator.</summary>
    public BigInteger Denominator { get; }
    /// <summary>Gets a value indicating whether the fraction has a positive denominator.</summary>
    public bool IsValid => Denominator > 0;
    /// <summary>Gets a value indicating whether the fraction is valid and zero.</summary>
    public bool IsZero => IsValid && Numerator.IsZero;

    private CampaignRewardFraction(BigInteger numerator, BigInteger denominator)
    {
        Numerator = numerator;
        Denominator = denominator;
    }

    /// <summary>Creates a reduced nonnegative fraction within the bit bound.</summary>
    public static bool TryCreate(BigInteger numerator, BigInteger denominator, out CampaignRewardFraction result)
    {
        result = default;
        if (numerator < 0 || denominator <= 0
            || numerator.GetBitLength() > 2 * MaxBits || denominator.GetBitLength() > 2 * MaxBits)
            return false;
        var gcd = BigInteger.GreatestCommonDivisor(numerator, denominator);
        numerator /= gcd;
        denominator /= gcd;
        if (numerator.GetBitLength() > MaxBits || denominator.GetBitLength() > MaxBits) return false;
        result = new(numerator, denominator);
        return true;
    }

    /// <summary>Adds two valid fractions with exact reduction.</summary>
    public bool TryAdd(CampaignRewardFraction other, out CampaignRewardFraction result)
    {
        result = default;
        if (!IsValid || !other.IsValid) return false;
        var gcd = BigInteger.GreatestCommonDivisor(Denominator, other.Denominator);
        var left = other.Denominator / gcd;
        var right = Denominator / gcd;
        return TryCreate(Numerator * left + other.Numerator * right, Denominator * left, out result);
    }

    /// <summary>Multiplies two valid fractions with exact cross-reduction.</summary>
    public bool TryMultiply(CampaignRewardFraction other, out CampaignRewardFraction result)
    {
        result = default;
        if (!IsValid || !other.IsValid) return false;
        var g1 = BigInteger.GreatestCommonDivisor(Numerator, other.Denominator);
        var g2 = BigInteger.GreatestCommonDivisor(other.Numerator, Denominator);
        return TryCreate((Numerator / g1) * (other.Numerator / g2),
            (Denominator / g2) * (other.Denominator / g1), out result);
    }

    /// <summary>Subtracts one valid fraction from another without a negative result.</summary>
    public bool TrySubtract(CampaignRewardFraction other, out CampaignRewardFraction result)
    {
        result = default;
        if (!IsValid || !other.IsValid) return false;
        var gcd = BigInteger.GreatestCommonDivisor(Denominator, other.Denominator);
        var left = other.Denominator / gcd;
        var right = Denominator / gcd;
        return TryCreate(Numerator * left - other.Numerator * right, Denominator * left, out result);
    }

    /// <summary>Divides by a valid nonzero fraction.</summary>
    public bool TryDivide(CampaignRewardFraction other, out CampaignRewardFraction result)
    {
        result = default;
        if (!IsValid || !other.IsValid || other.IsZero) return false;
        return TryMultiply(new(other.Denominator, other.Numerator), out result);
    }

    /// <summary>Compares two valid fractions exactly.</summary>
    public bool TryCompare(CampaignRewardFraction other, out int comparison)
    {
        comparison = 0;
        if (!IsValid || !other.IsValid) return false;
        comparison = (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);
        return true;
    }
}
