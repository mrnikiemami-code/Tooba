using System.Buffers.Binary;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Read-only, externally managed secret projection. Configuration identifies only
/// its mount directory, never key bytes. The owner must provision an atomic, access-controlled
/// read-only secret mount. A missing/malformed/mismatched generation is unavailable.</summary>
internal sealed class PromotionCouponMountedKeyAuthority(IConfiguration configuration,
    ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores, ICurrentAuthenticatedUser user,
    CampaignRewardEvaluationSettings settings, ILogger<PromotionCouponMountedKeyAuthority> logger)
    : IPromotionCouponKeyAuthority
{
    internal const string MountDirectorySetting = "Promotion:Coupon:ManagedKeyMountDirectory";
    private const int HeaderSize = 68;
    private const int ChecksumSize = 32;
    private const int MinKeySize = 32;
    private const int MaxKeySize = 64;
    private const int MaximumEnvelopeSize = HeaderSize + 2 * MaxKeySize + ChecksumSize;

    public async Task<PromotionCouponKeyLease?> ReadAsync(CampaignPolicyScope scope, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var context = commerce.Current;
        var store = stores.Current;
        var actor = user.UserId;
        bool Current() => System.Transactions.Transaction.Current is null && user.IsAuthenticated
            && actor is Guid id && id != Guid.Empty && user.UserId == actor
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        if (!Current()) return null;
        // A path is not a secret or approval. Never read raw key material from
        // appsettings, environment variable values, database or a default location.
        var directory = configuration[MountDirectorySetting];
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory)) return null;
        var buffer = new byte[MaximumEnvelopeSize + 1];
        PromotionCouponKeyLease? lease = null;
        try
        {
            var ns = CampaignEconomicPublicationPolicy.ScopeHash(scope, new CampaignRewardWorkBudget(settings), ct);
            var file = Path.Combine(directory, ns + ".keyring");
            // One opened descriptor survives atomic replacement of the mount entry.
            // No directory enumeration, writes, legacy probing, cached secret or fallback.
            int count = 0;
            await using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                if (stream.Length is < HeaderSize + MinKeySize + ChecksumSize or > MaximumEnvelopeSize || !Current()) return null;
                while (count < buffer.Length)
                {
                    int read = await stream.ReadAsync(buffer.AsMemory(count), ct);
                    if (read == 0) break;
                    count += read;
                }
            }
            if (!Current() || count > MaximumEnvelopeSize) return null;
            lease = Parse(buffer, count, ns);
            if (!Current()) return null;
            var owned = lease;
            lease = null; // only the returned lease transfers ownership
            return owned;
        }
        catch (Exception ex)
        {
            ct.ThrowIfCancellationRequested();
            logger.LogWarning("Protected coupon mounted key lease unavailable: {FailureType}", ex.GetType().Name);
            return null;
        }
        finally
        {
            lease?.Dispose();
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    // Big-endian fixed envelope: magic, scope digest, generation, current/previous
    // version, previous UTC ticks (zero if absent), key lengths, key bytes, SHA256.
    // Checksum detects torn projection, not malicious write access to the mount.
    internal static PromotionCouponKeyLease? Parse(byte[] buffer, int count, string scopeFingerprint)
    {
        if (buffer is null || count < HeaderSize + MinKeySize + ChecksumSize || count > MaximumEnvelopeSize
            || count > buffer.Length || !CampaignCanonicalWriter.IsFingerprint(scopeFingerprint)) return null;
        var envelope = buffer.AsSpan(0, count);
        if (!envelope[..8].SequenceEqual("TOOBAK01"u8)
            || !envelope.Slice(8, 32).SequenceEqual(Convert.FromHexString(scopeFingerprint))) return null;
        Span<byte> digest = stackalloc byte[ChecksumSize];
        SHA256.HashData(envelope[..^ChecksumSize], digest);
        bool intact = CryptographicOperations.FixedTimeEquals(digest, envelope[^ChecksumSize..]);
        CryptographicOperations.ZeroMemory(digest);
        if (!intact) return null;
        long generation = BinaryPrimitives.ReadInt64BigEndian(envelope.Slice(40, 8));
        int currentVersion = BinaryPrimitives.ReadInt32BigEndian(envelope.Slice(48, 4));
        int previousVersion = BinaryPrimitives.ReadInt32BigEndian(envelope.Slice(52, 4));
        long previousTicks = BinaryPrimitives.ReadInt64BigEndian(envelope.Slice(56, 8));
        int currentLength = BinaryPrimitives.ReadUInt16BigEndian(envelope.Slice(64, 2));
        int previousLength = BinaryPrimitives.ReadUInt16BigEndian(envelope.Slice(66, 2));
        if (generation <= 0 || currentVersion <= 0 || currentLength is < MinKeySize or > MaxKeySize
            || count != HeaderSize + currentLength + previousLength + ChecksumSize) return null;

        DateTimeOffset? previousUntil = null;
        if (previousVersion == 0)
        {
            if (previousTicks != 0 || previousLength != 0) return null;
        }
        else
        {
            if (previousVersion < 0 || previousVersion >= currentVersion || previousTicks <= 0
                || previousTicks > DateTimeOffset.MaxValue.UtcTicks || previousTicks % 10 != 0
                || previousLength is < MinKeySize or > MaxKeySize) return null;
            previousUntil = new DateTimeOffset(previousTicks, TimeSpan.Zero);
            if (CryptographicOperations.FixedTimeEquals(envelope.Slice(HeaderSize, currentLength),
                    envelope.Slice(HeaderSize + currentLength, previousLength))) return null;
        }
        if (!PromotionCouponLookupKeys.HasKeyMaterial(envelope.Slice(HeaderSize, currentLength))
            || (previousVersion != 0
                && !PromotionCouponLookupKeys.HasKeyMaterial(envelope.Slice(HeaderSize + currentLength, previousLength))))
            return null;

        // Copy only after all structural, scope and integrity checks succeed.
        var current = envelope.Slice(HeaderSize, currentLength).ToArray();
        var previous = envelope.Slice(HeaderSize + currentLength, previousLength).ToArray();
        return new PromotionCouponKeyLease(generation, currentVersion, current,
            previousVersion == 0 ? null : previousVersion, previous, previousUntil);
    }
}
