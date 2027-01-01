using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tooba.Order.Contracts.FinancialLifecycle;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

internal sealed record EncodedOrderHistoricalFinancialSnapshot(string Payload, string PayloadFingerprint)
{
    public override string ToString() => nameof(EncodedOrderHistoricalFinancialSnapshot);
}

/// <summary>Exact original H2 bytes plus independent content checksum and original canonical
/// history digest. A missing or corrupt original is never reconstructed from current rows.</summary>
internal static class OrderHistoricalFinancialSnapshotCodec
{
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 32
    };

    internal static EncodedOrderHistoricalFinancialSnapshot? Encode(OrderHistoricalFinancialSnapshot history,
        IReadOnlyCollection<Guid> completeSellerOrderIds, long acceptedPayableMinor, int maxBytes, int rowBudget)
    {
        if (history is null || maxBytes <= 0 || !OrderHistoricalFinancialIntegrity.VerifyPersisted(history,
            history.SnapshotFingerprint, completeSellerOrderIds, acceptedPayableMinor, rowBudget)) return null;
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(history, Json);
            return bytes.Length > 0 && bytes.Length <= maxBytes
                ? new(Encoding.UTF8.GetString(bytes), Digest(bytes)) : null;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NotSupportedException)
        { return null; }
    }

    internal static OrderHistoricalFinancialSnapshot? Decode(string payload, string payloadFingerprint,
        string originalSnapshotFingerprint, IReadOnlyCollection<Guid> completeSellerOrderIds,
        long acceptedPayableMinor, int maxBytes, int rowBudget)
    {
        if (maxBytes <= 0 || string.IsNullOrEmpty(payload) || payload.Length > maxBytes
            || Encoding.UTF8.GetByteCount(payload) > maxBytes || !Hex(payloadFingerprint) || !Hex(originalSnapshotFingerprint))
            return null;
        try
        {
            var bytes = Encoding.UTF8.GetBytes(payload);
            if (Digest(bytes) != payloadFingerprint) return null;
            var history = JsonSerializer.Deserialize<OrderHistoricalFinancialSnapshot>(bytes, Json);
            if (history is null || !OrderHistoricalFinancialIntegrity.VerifyPersisted(history,
                originalSnapshotFingerprint, completeSellerOrderIds, acceptedPayableMinor, rowBudget)) return null;
            return JsonSerializer.SerializeToUtf8Bytes(history, Json).AsSpan().SequenceEqual(bytes) ? history : null;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NotSupportedException or OverflowException)
        { return null; }
    }

    private static bool Hex(string? value) => value is { Length: 64 }
        && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
