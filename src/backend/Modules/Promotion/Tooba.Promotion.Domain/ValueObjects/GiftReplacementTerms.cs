using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Lifecycle states of one seller gift-replacement proposal.</summary>
public static class GiftReplacementProposalStatuses
{
    /// <summary>Awaiting campaign owner review.</summary>
    public const string Pending = "pending";
    /// <summary>Owner approved the exact proposed terms; participation was finalized.</summary>
    public const string Approved = "approved";
    /// <summary>Owner rejected the proposal; the original letter stays unanswered.</summary>
    public const string Rejected = "rejected";
    /// <summary>The seller withdrew its pending proposal.</summary>
    public const string Withdrawn = "withdrawn";
    /// <summary>The underlying letter or contract changed while the proposal was pending.</summary>
    public const string Invalidated = "invalidated";

    /// <summary>All persisted proposal statuses.</summary>
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        Pending, Approved, Rejected, Withdrawn, Invalidated,
    };
}

/// <summary>One funding share of a displayed replacement side, in frozen minor units.</summary>
public sealed record GiftReplacementShareTerms(
    Guid AllocationId,
    int AllocationOrder,
    string PartyType,
    Guid? PartyId,
    int ShareBps,
    long ShareAmountMinor);

/// <summary>
/// Frozen economic side (original or proposed) of one gift-row replacement. Both sides use the same
/// funding plan, authority, market, currency and scale; only the gift reference and its resolved
/// price/shares differ.
/// </summary>
public sealed record GiftReplacementSideTerms(
    Guid RevisionId,
    Guid BenefitId,
    Guid? TierId,
    Guid GiftRowId,
    string RowKind,
    Guid ReferenceOfferId,
    Guid? BundleId,
    long? BundleRevision,
    decimal Quantity,
    string Authority,
    Guid PlanId,
    string Market,
    string Currency,
    int CurrencyDecimalPlaces,
    int SalesChannel,
    Guid PriceId,
    long UnitPriceMinor,
    long TotalMinor,
    long CustomerChargeMinor,
    IReadOnlyList<GiftReplacementShareTerms> Shares);

/// <summary>Canonical serialization and SHA-256 binding of displayed gift-replacement terms.</summary>
public static class GiftReplacementTerms
{
    private const string SidePrefix = "gift-replacement-side-v1";
    private const string TermsPrefix = "gift-replacement-terms-v1";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Serializes one side compactly for durable proposal/agreement audit.</summary>
    public static string Serialize(GiftReplacementSideTerms side) => JsonSerializer.Serialize(side, JsonOptions);

    /// <summary>Parses persisted side terms; malformed audit JSON never becomes display authority.</summary>
    public static GiftReplacementSideTerms? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<GiftReplacementSideTerms>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Lowercase SHA-256 of one exact side's displayed economics.</summary>
    public static string Fingerprint(GiftReplacementSideTerms side)
    {
        if (side.Shares is null) throw new ArgumentException("shares are required", nameof(side));
        var b = new StringBuilder();
        b.Append(SidePrefix).Append('|')
            .Append(side.RevisionId.ToString("D")).Append('|')
            .Append(side.BenefitId.ToString("D")).Append('|')
            .Append(side.TierId?.ToString("D") ?? "-").Append('|')
            .Append(side.GiftRowId.ToString("D")).Append('|')
            .Append(side.RowKind).Append('|')
            .Append(side.ReferenceOfferId.ToString("D")).Append('|')
            .Append(side.BundleId?.ToString("D") ?? "-").Append('|')
            .Append(side.BundleRevision?.ToString(CultureInfo.InvariantCulture) ?? "-").Append('|')
            .Append(CampaignQuantity.ExactText(side.Quantity)).Append('|')
            .Append(side.Authority).Append('|')
            .Append(side.PlanId.ToString("D")).Append('|')
            .Append(side.Market).Append('|')
            .Append(side.Currency).Append('|')
            .Append(side.CurrencyDecimalPlaces.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(side.SalesChannel.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(side.PriceId.ToString("D")).Append('|')
            .Append(side.UnitPriceMinor.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(side.TotalMinor.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(side.CustomerChargeMinor.ToString(CultureInfo.InvariantCulture)).Append('\n');
        foreach (var share in side.Shares.OrderBy(x => x.AllocationOrder).ThenBy(x => x.AllocationId))
            b.Append("share|").Append(share.AllocationId.ToString("D")).Append('|')
                .Append(share.AllocationOrder.ToString(CultureInfo.InvariantCulture)).Append('|')
                .Append(share.PartyType).Append('|')
                .Append(share.PartyId?.ToString("D") ?? "-").Append('|')
                .Append(share.ShareBps.ToString(CultureInfo.InvariantCulture)).Append('|')
                .Append(share.ShareAmountMinor.ToString(CultureInfo.InvariantCulture)).Append('\n');
        return Sha256Hex(b.ToString());
    }

    /// <summary>Fingerprint binding the request, revision, supplier and both exact displayed sides.</summary>
    public static string CombineFingerprint(Guid requestId, Guid revisionId, Guid sellerPartyId,
        string originalSideFingerprint, string proposedSideFingerprint) =>
        Sha256Hex($"{TermsPrefix}|{requestId:D}|{revisionId:D}|{sellerPartyId:D}|{originalSideFingerprint}|{proposedSideFingerprint}");

    /// <summary>Lowercase SHA-256 hex helper shared by this aggregate's fingerprints.</summary>
    public static string Sha256Hex(string material) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material))).ToLowerInvariant();
}
