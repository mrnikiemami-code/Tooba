using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.Storefront;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>
/// Reads a single exact owner-controlled locator accompanying the existing S14 signed accepted-facts
/// projection. This file is deliberately NOT an approval/signature; the existing reserve gateway
/// independently verifies the signed actual plan. No signing secret or approval issuer is introduced.
/// </summary>
internal sealed class OrderPromotionCheckoutPreparedMaterialReader(
    IConfiguration configuration, IClock clock, ILogger<OrderPromotionCheckoutPreparedMaterialReader> logger)
    : IOrderPromotionCheckoutPreparedMaterialReader
{
    internal const string DirectorySetting = "Order:PromotionCheckout:PreparedMaterialDirectory";
    internal const string Purpose = "tooba.order.promotion-checkout.material-locator.v2";
    private const int MaximumBytes = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 20,
    };

    // The owner supplies this small locator plus the independent S14 signed accepted-facts
    // approval. A locator without its matching signed document cannot cause an accepted intent.
    internal sealed record Locator(string Purpose, string AcceptanceReference, string ProposalId,
        string ProposalMaterialFingerprint, string PayableFingerprint, OrderPromotionCheckoutPreparedMaterial Prepared);

    public async Task<OrderPromotionCheckoutPreparedMaterial?> ReadPreparedAsync(
        OrderPromotionCheckoutAcceptanceBinding binding, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (System.Transactions.Transaction.Current is not null || binding is null
            || binding.IsNoEligible || clock.UtcNow >= binding.QuoteValidUntil
            || !ValidReference(binding.AcceptanceReference)) return null;
        var directory = configuration[DirectorySetting];
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory)) return null;
        byte[] buffer = [];
        try
        {
            // Only the derived 64-character hex digest can enter the path. No enumeration,
            // user filename, writes, directory creation, fallback, cache, or network request.
            var file = Path.Combine(directory, binding.AcceptanceReference[4..] + ".accepted-material.json");
            await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var length = stream.Length;
            if (length <= 0 || length > MaximumBytes) return null;
            buffer = new byte[checked((int)length + 1)];
            var count = 0;
            while (count < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(count), token);
                if (read == 0) break;
                count += read;
            }
            token.ThrowIfCancellationRequested();
            if (count != length) return null;
            return Decode(buffer.AsMemory(0, count), binding, clock.UtcNow);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or OverflowException)
        {
            token.ThrowIfCancellationRequested();
            logger.LogWarning("Order promotion accepted material locator unavailable: {FailureType}", ex.GetType().Name);
            return null;
        }
        finally { CryptographicOperations.ZeroMemory(buffer); }
    }

    internal static OrderPromotionCheckoutPreparedMaterial? Decode(ReadOnlyMemory<byte> bytes,
        OrderPromotionCheckoutAcceptanceBinding binding, DateTimeOffset now)
    {
        if (bytes.Length is <= 0 or > MaximumBytes || binding is null || binding.IsNoEligible
            || !ValidReference(binding.AcceptanceReference) || now >= binding.QuoteValidUntil) return null;
        try
        {
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 20 });
            if (document.RootElement.ValueKind != JsonValueKind.Object || !Unique(document.RootElement)) return null;
            var locator = document.RootElement.Deserialize<Locator>(Json);
            if (locator is null || locator.Purpose != Purpose || locator.AcceptanceReference != binding.AcceptanceReference
                || locator.ProposalId != binding.ProposalId || locator.ProposalMaterialFingerprint != binding.ProposalMaterialFingerprint
                || locator.PayableFingerprint != binding.PayableFingerprint
                || locator.Prepared is not { } prepared || prepared.Key != binding.Key
                || prepared.CartVersion != binding.CartVersion || prepared.IntentSchemaVersion <= 0
                || prepared.PolicyVersion <= 0 || !Hex(prepared.AcceptedPlanFingerprint)
                || prepared.Material is not { Selections: not null, Scope: not null } material
                || material.Scope != binding.Scope || material.AcceptanceReference != binding.AcceptanceReference
                || material.Currency != binding.Currency || material.CurrencyScale != binding.CurrencyScale
                || !Hex(material.PlanId) || !Hex(material.PolicyFingerprint) || material.Generation <= 0
                || material.ValidFrom.Offset != TimeSpan.Zero || material.ValidUntil.Offset != TimeSpan.Zero
                || material.ValidFrom > now || now >= material.ValidUntil || material.ValidUntil > binding.QuoteValidUntil
                || material.Selections.Payment != binding.Selections.Payment
                || material.Selections.ShippingSelectionRevision != binding.Selections.ShippingSelectionRevision
                || material.Selections.ProtectedCouponReference != binding.Selections.ProtectedCouponReference
                || material.Selections.Gifts is not { } gifts || gifts.Count != binding.Selections.Gifts.Count
                || !gifts.ToHashSet().SetEquals(binding.Selections.Gifts)) return null;
            // This is a locator only. Do not skip coordinator.AcceptAsync verification even if
            // decoding succeeds; unsigned locator content has exactly zero economic authority.
            return prepared;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException)
        { return null; }
    }

    private static bool ValidReference(string? value) =>
        value is { Length: 68 } && value.StartsWith("s15:", StringComparison.Ordinal) && Hex(value[4..]);

    private static bool Hex(string? value) => value is { Length: 64 }
        && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool Unique(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
                if (!names.Add(property.Name) || !Unique(property.Value)) return false;
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) if (!Unique(item)) return false;
        return true;
    }
}
