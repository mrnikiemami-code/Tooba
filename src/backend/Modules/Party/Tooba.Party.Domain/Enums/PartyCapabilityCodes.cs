namespace Tooba.Party.Domain.Enums;

/// <summary>
/// کد قابلیت تجاری گسترش‌پذیر روی سازمان. یک سازمان می‌تواند چند قابلیت داشته باشد.
/// </summary>
public static class PartyCapabilityCodes
{
    /// <summary>
    /// درز فروشنده؛ در این foundation فعال‌سازی onboarding نیست.
    /// </summary>
    public const string Seller = "seller";

    /// <summary>
    /// درز آژانس.
    /// </summary>
    public const string Agency = "agency";

    /// <summary>
    /// درز خریدار سازمانی.
    /// </summary>
    public const string CorporateBuyer = "corporate_buyer";

    /// <summary>
    /// Commercial partner capability (S11 partner master): an organization pre-established
    /// by an authorized marketplace operator outside any campaign. Does not imply settlement
    /// support for multiple partners or campaign-level agreement state.
    /// </summary>
    public const string Partner = "partner";
}
