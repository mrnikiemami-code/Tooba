using System.Numerics;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Reduced, nonnegative exact rational. Default is invalid, not zero.
/// The bit bound limits adversarial denominator growth across composed calculations.</summary>
public readonly record struct CampaignRewardFraction
{
    private const int MaxBits = 4096;
    /// <summary>صورت کسر دقیق.</summary>
    public BigInteger Numerator { get; }
    /// <summary>مخرج مثبت کسر دقیق.</summary>
    public BigInteger Denominator { get; }
    /// <summary>اعتبار مخرج کسر.</summary>
    public bool IsValid => Denominator > 0;
    /// <summary>صفر بودن کسر معتبر.</summary>
    public bool IsZero => IsValid && Numerator.IsZero;

    private CampaignRewardFraction(BigInteger numerator, BigInteger denominator)
    {
        Numerator = numerator;
        Denominator = denominator;
    }

    /// <summary>کسر معتبر و نرمال‌شده را می‌سازد.</summary>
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

    /// <summary>جمع دقیق دو کسر با کنترل حدود.</summary>
    public bool TryAdd(CampaignRewardFraction other, out CampaignRewardFraction result)
    {
        result = default;
        if (!IsValid || !other.IsValid) return false;
        var gcd = BigInteger.GreatestCommonDivisor(Denominator, other.Denominator);
        var left = other.Denominator / gcd;
        var right = Denominator / gcd;
        return TryCreate(Numerator * left + other.Numerator * right, Denominator * left, out result);
    }

    /// <summary>ضرب دقیق دو کسر با کنترل حدود.</summary>
    public bool TryMultiply(CampaignRewardFraction other, out CampaignRewardFraction result)
    {
        result = default;
        if (!IsValid || !other.IsValid) return false;
        var g1 = BigInteger.GreatestCommonDivisor(Numerator, other.Denominator);
        var g2 = BigInteger.GreatestCommonDivisor(other.Numerator, Denominator);
        return TryCreate((Numerator / g1) * (other.Numerator / g2),
            (Denominator / g2) * (other.Denominator / g1), out result);
    }

    /// <summary>تفریق دقیق دو کسر با کنترل حدود.</summary>
    public bool TrySubtract(CampaignRewardFraction other, out CampaignRewardFraction result)
    {
        result = default;
        if (!IsValid || !other.IsValid) return false;
        var gcd = BigInteger.GreatestCommonDivisor(Denominator, other.Denominator);
        var left = other.Denominator / gcd;
        var right = Denominator / gcd;
        return TryCreate(Numerator * left - other.Numerator * right, Denominator * left, out result);
    }

    /// <summary>تقسیم دقیق دو کسر معتبر.</summary>
    public bool TryDivide(CampaignRewardFraction other, out CampaignRewardFraction result)
    {
        result = default;
        if (!IsValid || !other.IsValid || other.IsZero) return false;
        return TryMultiply(new(other.Denominator, other.Numerator), out result);
    }

    /// <summary>مقایسه دقیق دو کسر بدون تبدیل اعشاری.</summary>
    public bool TryCompare(CampaignRewardFraction other, out int comparison)
    {
        comparison = 0;
        if (!IsValid || !other.IsValid) return false;
        comparison = (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);
        return true;
    }
}
