using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Tooba.Catalog.Application.Bundles.Models;

/// <summary>Canonical fingerprint of the material composition in a Catalog bundle revision.</summary>
public static class BundleCompositionFingerprint
{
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
