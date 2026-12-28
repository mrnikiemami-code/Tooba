using System.Globalization;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Exact authoring quantities on the existing decimal/JSON-number contract.</summary>
public static class CampaignQuantity
{
    /// <summary>Maximum authored decimal places supported by the quantity contract.</summary>
    public const int MaximumPrecision = 6;
    private const decimal MaximumSafeScaled = 9007199254740991m;
    private const decimal MaximumWhole = 99999999999999m;

    /// <summary>Exact scaled integer for domain arithmetic; no binary floating-point conversion.</summary>
    public static bool TryToScaled(decimal value, int precision, out long scaled, bool allowZero = false)
    {
        scaled = 0;
        if (precision is < 0 or > MaximumPrecision || value < 0 || (!allowZero && value == 0)
            || value >= MaximumWhole + 1) return false;
        decimal factor = 1;
        for (var i = 0; i < precision; i++) factor *= 10;
        var candidate = value * factor;
        if (candidate > MaximumSafeScaled || decimal.Truncate(candidate) != candidate
            || candidate / factor != value) return false;
        scaled = (long)candidate;
        return true;
    }

    /// <summary>Checks scale, storage range and lossless numeric wire representation, without rounding.</summary>
    public static bool IsExact(decimal value, int precision, bool allowZero = false)
    {
        if (precision is < 0 or > MaximumPrecision || value < 0 || (!allowZero && value == 0)
            || value >= MaximumWhole + 1) return false;
        decimal factor = 1;
        for (var i = 0; i < precision; i++) factor *= 10;
        var scaled = value * factor;
        if (scaled > MaximumSafeScaled || decimal.Truncate(scaled) != scaled) return false;
        // Verify the existing JSON number transport only; domain and storage arithmetic stay decimal.
        return decimal.TryParse(((double)value).ToString("R", CultureInfo.InvariantCulture),
            NumberStyles.Float, CultureInfo.InvariantCulture, out var reconstructed) && reconstructed == value;
    }

    /// <summary>Checks that at least one allowed exact scale represents the quantity.</summary>
    public static bool IsExactAtAnyScale(decimal value, int maxPrecision, bool allowZero = false)
    {
        if (maxPrecision is < 0 or > MaximumPrecision) return false;
        for (var precision = 0; precision <= maxPrecision; precision++)
            if (IsExact(value, precision, allowZero)) return true;
        return false;
    }

    /// <summary>Invariant exact decimal echo for verifying JSON number reconstruction.</summary>
    public static string ExactText(decimal value) =>
        value.ToString("0.############################", CultureInfo.InvariantCulture);
}
