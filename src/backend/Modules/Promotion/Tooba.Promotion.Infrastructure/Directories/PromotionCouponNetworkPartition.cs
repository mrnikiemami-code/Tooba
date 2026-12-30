using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Distinct stable owner-keyed transport partition. The 32-byte key is
/// externally managed and pinned by a signed rate approval, never a coupon code
/// key or public configuration field. The raw network address never leaves memory.</summary>
internal sealed class PromotionCouponNetworkPartition(IEnumerable<IPlatformVerifiedRequestNetworkReader> readers,
    IConfiguration configuration, ILogger<PromotionCouponNetworkPartition> logger)
{
    internal const string DirectorySetting = "Promotion:Coupon:VerifiedNetworkKeyMountDirectory";
    internal async Task<string?> ReadAsync(Guid actor, string scopeFingerprint, string keyFingerprint,
        CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!CampaignCanonicalWriter.IsFingerprint(scopeFingerprint)
            || !CampaignCanonicalWriter.IsFingerprint(keyFingerprint)) return null;
        var sources = readers.Take(2).ToArray();
        if (sources.Length != 1 || sources[0].ReadForAuthenticatedActor(actor) is not { } before) return null;
        var directory = configuration[DirectorySetting];
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory)) return null;
        byte[] key = new byte[33];
        try
        {
            budget.ChargeWork(1); budget.ChargePayload(key.Length);
            await using var stream = new FileStream(Path.Combine(directory, scopeFingerprint + ".network-key"),
                FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length != 32) return null;
            int count = 0;
            while (count < key.Length)
            {
                int read = await stream.ReadAsync(key.AsMemory(count), ct);
                if (read == 0) break;
                count += read;
            }
            if (count != 32 || sources[0].ReadForAuthenticatedActor(actor) is not { } after
                || !before.Equals(after)) return null;
            return Bind(scopeFingerprint, keyFingerprint, before, key.AsSpan(0, count));
        }
        catch (CampaignCompositionBudgetExceededException) { throw; }
        catch (Exception ex)
        {
            ct.ThrowIfCancellationRequested();
            logger.LogWarning("Protected coupon network partition unavailable: {FailureType}", ex.GetType().Name);
            return null;
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    internal static string? Bind(string scopeFingerprint, string keyFingerprint, IPAddress address, ReadOnlySpan<byte> key)
    {
        if (!CampaignCanonicalWriter.IsFingerprint(scopeFingerprint)
            || !CampaignCanonicalWriter.IsFingerprint(keyFingerprint) || address is null || key.Length != 32
            || !PromotionCouponLookupKeys.HasKeyMaterial(key)) return null;
        Span<byte> digest = stackalloc byte[32];
        Span<byte> material = stackalloc byte[64]; // domain + exact scope + address family + IPv6
        try
        {
            SHA256.HashData(key, digest);
            if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(keyFingerprint))) return null;
            if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
            if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.None)) return null;
            ReadOnlySpan<byte> domain = "tooba.net.v1"u8;
            domain.CopyTo(material);
            Convert.FromHexString(scopeFingerprint).CopyTo(material.Slice(domain.Length, 32));
            int offset = domain.Length + 32;
            if (!address.TryWriteBytes(material[(offset + 1)..], out var written) || written is not (4 or 16)) return null;
            material[offset] = (byte)written;
            HMACSHA256.HashData(key, material[..(offset + 1 + written)], digest);
            return Convert.ToHexString(digest).ToLowerInvariant();
        }
        finally { CryptographicOperations.ZeroMemory(digest); CryptographicOperations.ZeroMemory(material); }
    }
}
