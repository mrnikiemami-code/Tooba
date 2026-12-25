using Tooba.BuildingBlocks;
using Tooba.Pricing.Contracts.Errors;

namespace Tooba.Pricing.Domain.ValueObjects;

/// <summary>
/// ISO currency owned by the Pricing domain. Display units such as toman are rejected.
/// </summary>
public readonly record struct AuthoredCurrency
{
    /// <summary>Three-letter ISO code such as IRR or USD.</summary>
    public string Value { get; }

    private AuthoredCurrency(string value) => Value = value;

    /// <summary>Normalizes a currency code. Does not infer currency from locale.</summary>
    public static AuthoredCurrency Parse(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new SemanticException(new SemanticError(PricingErrorCodes.CurrencyInvalid));
        }

        var code = raw.Trim().ToUpperInvariant();
        if (code is "TMN" or "IRT" or "TOMAN")
        {
            throw new SemanticException(new SemanticError(PricingErrorCodes.CurrencyDisplayUnit));
        }

        if (code.Length != 3 || !code.All(char.IsAsciiLetter))
        {
            throw new SemanticException(new SemanticError(PricingErrorCodes.CurrencyInvalid));
        }

        return new AuthoredCurrency(code);
    }

    /// <summary>Canonical authored scale; the existing zero/two-digit policy is retained
    /// and supported three-decimal currencies use their full minor-unit precision.</summary>
    public int Scale => Value switch
    {
        "IRR" or "JPY" or "KRW" => 0,
        "BHD" or "IQD" or "JOD" or "KWD" or "LYD" or "OMR" or "TND" => 3,
        _ => 2,
    };

    /// <inheritdoc />
    public override string ToString() => Value;
}
