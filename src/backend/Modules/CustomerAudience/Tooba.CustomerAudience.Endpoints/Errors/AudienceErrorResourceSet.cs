using System.Globalization;
using System.Resources;
using Tooba.BuildingBlocks.Localization;

namespace Tooba.CustomerAudience.Endpoints.Errors;

/// <summary>Resource lookup is delegated to the central culture pipeline.</summary>
public sealed class AudienceErrorResourceSet : IErrorResourceSet
{
    private static readonly ResourceManager Manager = new("Tooba.CustomerAudience.Endpoints.Resources.AudienceErrors", typeof(AudienceErrorResourceSet).Assembly);
    /// <inheritdoc />
    public bool Owns(string localizationKey) => localizationKey.StartsWith("customer-audience.", StringComparison.OrdinalIgnoreCase);
    /// <inheritdoc />
    public string? GetString(string localizationKey, CultureInfo culture) => Manager.GetString(localizationKey, culture);
}
