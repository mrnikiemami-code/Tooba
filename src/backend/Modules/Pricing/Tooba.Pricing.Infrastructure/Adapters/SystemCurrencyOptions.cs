namespace Tooba.Pricing.Infrastructure.Adapters;

/// <summary>
/// Trusted commercial configuration of the system currency reference (`Pricing:Currencies`).
/// Currency metadata is commercial configuration, not locale or market.
/// </summary>
public sealed class PricingCurrenciesOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Pricing";

    /// <summary>Configured currencies.</summary>
    public List<PricingCurrencyEntry> Currencies { get; set; } = [];

    /// <summary>Owner-approved historical rates. An empty configuration means no cross-currency history proof.</summary>
    public List<PricingHistoricalRateEntry> HistoricalRates { get; set; } = [];
}

/// <summary>One configured system currency.</summary>
public sealed class PricingCurrencyEntry
{
    /// <summary>Three-letter ISO code (IRR, USD, ...).</summary>
    public string Code { get; set; } = "";

    /// <summary>English display name.</summary>
    public string EnglishName { get; set; } = "";

    /// <summary>Native display name.</summary>
    public string NativeName { get; set; } = "";

    /// <summary>Authored precision for this currency (IRR is 0).</summary>
    public int DecimalPlaces { get; set; } = 2;

    /// <summary>Display ordering.</summary>
    public int SortOrder { get; set; }

    /// <summary>Whether the currency may be selected for new authored prices.</summary>
    public bool Active { get; set; } = true;
}

/// <summary>One versioned, directional, historical rate supplied by the commercial configuration owner.</summary>
public sealed class PricingHistoricalRateEntry
{
    /// <summary>Stable authoritative identity.</summary>
    public Guid RateId { get; set; }
    /// <summary>Positive source version.</summary>
    public long Version { get; set; }
    /// <summary>Source ISO currency.</summary>
    public string SourceCurrency { get; set; } = "";
    /// <summary>Destination ISO currency.</summary>
    public string TargetCurrency { get; set; } = "";
    /// <summary>Destination major units per source major unit.</summary>
    public decimal Rate { get; set; }
    /// <summary>Inclusive effective UTC instant.</summary>
    public DateTimeOffset ValidFrom { get; set; }
    /// <summary>Exclusive end; null means explicitly open-ended.</summary>
    public DateTimeOffset? ValidTo { get; set; }
    /// <summary>Inactive versions cannot prove a conversion.</summary>
    public bool Active { get; set; } = true;
}
