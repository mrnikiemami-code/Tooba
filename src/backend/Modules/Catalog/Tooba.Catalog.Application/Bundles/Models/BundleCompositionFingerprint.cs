using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Tooba.Catalog.Application.Bundles.Models;

/// <summary>Canonical fingerprint of the material composition in a Catalog bundle revision.</summary>
public static class BundleCompositionFingerprint
{
    /// <summary>Validates the canonical immutable shape shared by the write and exact-read paths.</summary>
    public static bool HasValidShape(BundleRevisionWriteModel model, string token, string currency) =>
        model.BundleId != Guid.Empty && model.BundleRevision >= 1 && model.SellerPartyId != Guid.Empty
        && (token is "fixed_all_of" or "choose_n")
        && currency is { Length: 3 } && currency.All(c => c is >= 'A' and <= 'Z')
        && model.Components is { Count: >= 1 and <= 200 }
        && model.Components.All(c => c.OfferId != Guid.Empty && c.SellerPartyId != Guid.Empty
            && c.Quantity > 0m && decimal.Round(c.Quantity, 6) == c.Quantity)
        && model.Components.Select(c => c.OfferId).Distinct().Count() == model.Components.Count
        && model.Components.Any(c => c.SellerPartyId == model.SellerPartyId);

    /// <summary>Computes the server-owned digest from normalized, validated composition input.</summary>
    public static string Compute(BundleRevisionWriteModel model, string token, string currency)
    {
        var components = model.Components
            .OrderBy(c => c.OfferId)
            .Select(c => $"{c.OfferId:N}:{c.Quantity.ToString("0.######", CultureInfo.InvariantCulture)}:{c.SellerPartyId:N}");
        var canonical = new StringBuilder()
            .Append("bundle-v1")
            .Append('|').Append(model.BundleId.ToString("N"))
            .Append('|').Append(model.BundleRevision.ToString(CultureInfo.InvariantCulture))
            .Append('|').Append(token)
            .Append('|').Append(model.SellerPartyId.ToString("N"))
            .Append('|').Append(currency)
            .Append('|').AppendJoin('|', components)
            .ToString();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }
}
