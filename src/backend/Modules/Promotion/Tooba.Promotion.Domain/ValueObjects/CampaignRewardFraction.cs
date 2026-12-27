using System.Numerics;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Reduced, nonnegative exact rational. Default is invalid, not zero.
/// The bit bound limits adversarial denominator growth across composed calculations.</summary>
public readonly record struct CampaignRewardFraction
{
    private const int MaxBits = 4096;
    public BigInteger Numerator { get; }
    public BigInteger Denominator { get; }
    public bool IsValid => Denominator > 0;
    public bool IsZero => IsValid && Numerator.IsZero;

    private CampaignRewardFraction(BigInteger numerator, BigInteger denominator)
    {
        Numerator = numerator;
        Denominator = denominator;
    }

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

    public bool TryAdd(CampaignRewardFraction other, out CampaignRewardFraction result)
    {
        result = default;
        if (!IsValid || !other.IsValid) return false;
        var gcd = BigInteger.GreatestCommonDivisor(Denominator, other.Denominator);
        var left = other.Denominator / gcd;
        var right = Denominator / gcd;
        return TryCreate(Numerator * left + other.Numerator * right, Denominator * left, out result);
    }

    public bool TryMultiply(CampaignRewardFraction other, out CampaignRewardFraction result)
    {
        result = default;
        if (!IsValid || !other.IsValid) return false;
        var g1 = BigInteger.GreatestCommonDivisor(Numerator, other.Denominator);
        var g2 = BigInteger.GreatestCommonDivisor(other.Numerator, Denominator);
        return TryCreate((Numerator / g1) * (other.Numerator / g2),
            (Denominator / g2) * (other.Denominator / g1), out result);
    }

    public bool TrySubtract(CampaignRewardFraction other, out CampaignRewardFraction result)
    {
        result = default;
        if (!IsValid || !other.IsValid) return false;
        var gcd = BigInteger.GreatestCommonDivisor(Denominator, other.Denominator);
        var left = other.Denominator / gcd;
        var right = Denominator / gcd;
        return TryCreate(Numerator * left - other.Numerator * right, Denominator * left, out result);
    }

    public bool TryDivide(CampaignRewardFraction other, out CampaignRewardFraction result)
    {
        result = default;
        if (!IsValid || !other.IsValid || other.IsZero) return false;
        return TryMultiply(new(other.Denominator, other.Numerator), out result);
    }

    public bool TryCompare(CampaignRewardFraction other, out int comparison)
    {
        comparison = 0;
        if (!IsValid || !other.IsValid) return false;
        comparison = (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);
        return true;
    }
}
