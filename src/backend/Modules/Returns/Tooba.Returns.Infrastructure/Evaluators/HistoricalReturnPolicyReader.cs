using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Tooba.Returns.Domain.ValueObjects;

namespace Tooba.Returns.Infrastructure.Evaluators;

/// <summary>D03 treatment only when independently approved against the original accepted snapshot.</summary>
public enum HistoricalGiftTreatment
{
    /// <summary>Missing policy denies.</summary>
    Unknown = 0,
    /// <summary>Historical policy explicitly permits keeping gifts, without any clawback of their cost.</summary>
    KeepWithoutClawback = 1,
    /// <summary>Same keep policy and allows physical ordinary-gift return at zero buyer consideration.</summary>
    KeepOrReturnZero = 2,
}

/// <summary>Explicit D06 customer tax entitlement; an original D02 proof is independently required.</summary>
public enum HistoricalBuyerTaxTreatment
{
    /// <summary>No positive buyer tax adjustment admitted.</summary>
    Unknown = 0,
    /// <summary>Include exact original buyer tax under its frozen authorized D02 adjustment mode.</summary>
    IncludeVerifiedOriginal = 1,
}

/// <summary>Explicit D03 physical fixed-bundle handling. Unknown denies a bundle selection.</summary>
public enum HistoricalBundleTreatment
{
    /// <summary>Missing approval.</summary>
    Unknown = 0,
    /// <summary>Only complete fixed whole packages, with exact same-condition component inspection and custody.</summary>
    WholePackageVerifiedComponents = 1,
}

/// <summary>Explicit original D06 shipping entitlement; no proportional shipping guess.</summary>
public enum HistoricalShippingTreatment
{
    /// <summary>Only eligible merchandise and approved buyer line Tax.</summary>
    Unknown = 0,
    /// <summary>Original actual group consideration only when every original member is fully accepted in one case.</summary>
    FullGroupAllMembers = 1,
}

/// <summary>Owner-provided original policy binding, never supplied by a return caller. This source supports
/// net merchandise only; positive line tax, shipping or other-charge entitlement requires their owner evidence.</summary>
public sealed record HistoricalReturnPolicy(Guid PolicyId, long Version, string D03ApprovalReference,
    string D06ApprovalReference, DateTimeOffset ApprovedAt, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil,
    Guid CheckoutId, Guid SellerOrderId, string AcceptedSnapshotFingerprint, string Currency, int CurrencyScale,
    HistoricalReturnResidualRule ResidualRule, HistoricalGiftTreatment GiftTreatment, bool MerchandiseOnly,
    bool LowestReservedIntervalFirst,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] HistoricalBuyerTaxTreatment BuyerTax = HistoricalBuyerTaxTreatment.Unknown,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] HistoricalBundleTreatment BundleTreatment = HistoricalBundleTreatment.Unknown,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] HistoricalShippingTreatment ShippingTreatment = HistoricalShippingTreatment.Unknown);

/// <summary>Reads an explicit, original snapshot-specific approval from Returns owner configuration.
/// A new current policy is not a historical binding. No policy is seeded or inferred from Promotion rules.</summary>
public sealed class HistoricalReturnPolicyReader(IConfiguration configuration)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    /// <summary>Exact hash of the approved original configuration, for durable comparison across revisions.</summary>
    public static string Fingerprint(HistoricalReturnPolicy policy) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(policy)));

    /// <summary>Only one approved, matching historical binding may authorize the supported calculation.</summary>
    public HistoricalReturnPolicy? Read(HistoricalReturnBasis basis)
    {
        if (basis.Status != HistoricalReturnBasisStatus.Verified || basis.History is not { } history ||
            basis.Seller is not { } seller) return null;
        var configured = configuration.GetSection("Returns:PromotionHistoricalPolicies").GetChildren().Take(4097).ToArray();
        if (configured.Length > 4096) return null;
        var matches = new List<HistoricalReturnPolicy>();
        foreach (var entry in configured)
        {
            if (string.IsNullOrWhiteSpace(entry.Value) || entry.Value.Length > 16384) return null;
            HistoricalReturnPolicy? policy;
            try { policy = JsonSerializer.Deserialize<HistoricalReturnPolicy>(entry.Value, JsonOptions); }
            catch (JsonException) { return null; }
            if (policy is null) return null;
            if (policy.CheckoutId == history.CheckoutId && policy.SellerOrderId == seller.SellerOrderId &&
                policy.AcceptedSnapshotFingerprint == history.SnapshotFingerprint)
                matches.Add(policy);
        }
        if (matches.Count != 1) return null;
        var p = matches[0];
        return p.PolicyId != Guid.Empty && p.Version > 0 && !string.IsNullOrWhiteSpace(p.D03ApprovalReference) &&
            !string.IsNullOrWhiteSpace(p.D06ApprovalReference) && p.ApprovedAt != default &&
            p.ApprovedAt <= p.ValidFrom && p.ValidFrom <= history.AcceptedAt && history.AcceptedAt < p.ValidUntil &&
            p.Currency == history.Currency && p.CurrencyScale == history.CurrencyScale &&
            (p.MerchandiseOnly && p.ShippingTreatment == HistoricalShippingTreatment.Unknown ||
                !p.MerchandiseOnly && p.ShippingTreatment == HistoricalShippingTreatment.FullGroupAllMembers) &&
            p.LowestReservedIntervalFirst &&
            (p.BuyerTax is HistoricalBuyerTaxTreatment.Unknown or HistoricalBuyerTaxTreatment.IncludeVerifiedOriginal) &&
            (p.BundleTreatment is HistoricalBundleTreatment.Unknown or HistoricalBundleTreatment.WholePackageVerifiedComponents) &&
            (p.ResidualRule is HistoricalReturnResidualRule.FloorCumulative or HistoricalReturnResidualRule.NearestCumulative) &&
            (p.GiftTreatment is HistoricalGiftTreatment.KeepWithoutClawback or HistoricalGiftTreatment.KeepOrReturnZero)
            ? p : null;
    }
}
