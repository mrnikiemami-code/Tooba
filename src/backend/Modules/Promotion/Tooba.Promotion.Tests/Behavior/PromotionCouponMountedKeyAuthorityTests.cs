using System.Buffers.Binary;
using System.Security.Cryptography;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionCouponMountedKeyAuthorityTests
{
    private static readonly string Scope = new('a', 64);
    private static readonly DateTimeOffset Grace = DateTimeOffset.UnixEpoch.AddDays(1);

    // Explicit test-only bytes, never a production secret or provider registration.
    private static byte[] Envelope(int previousVersion = 1, int previousLength = 32, bool same = false)
    {
        var b = new byte[68 + 32 + previousLength + 32];
        "TOOBAK01"u8.CopyTo(b.AsSpan(0, 8));
        Convert.FromHexString(Scope).CopyTo(b, 8);
        BinaryPrimitives.WriteInt64BigEndian(b.AsSpan(40, 8), 2);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(48, 4), 2);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(52, 4), previousVersion);
        BinaryPrimitives.WriteInt64BigEndian(b.AsSpan(56, 8), previousVersion == 0 ? 0 : Grace.UtcTicks);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(64, 2), 32);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(66, 2), (ushort)previousLength);
        b.AsSpan(68, 32).Fill(7);
        b.AsSpan(100, previousLength).Fill(same ? (byte)7 : (byte)9);
        Seal(b);
        return b;
    }

    private static void Seal(byte[] bytes) =>
        SHA256.HashData(bytes.AsSpan(0, bytes.Length - 32), bytes.AsSpan(bytes.Length - 32));

    [Fact]
    public void Exact_scope_and_current_previous_generation_are_leased()
    {
        var data = Envelope();
        using var lease = Assert.IsType<PromotionCouponKeyLease>(
            PromotionCouponMountedKeyAuthority.Parse(data, data.Length, Scope));
        Assert.Equal(2L, lease.Generation);
        Assert.Equal(2, lease.CurrentVersion);
        Assert.Equal(1, lease.PreviousVersion);
        Assert.Equal(Grace, lease.PreviousUntil);
        Assert.True(lease.HasUsableKeys(Grace.AddSeconds(-1)));
        var currentOnly = Envelope(0, 0);
        using var single = Assert.IsType<PromotionCouponKeyLease>(
            PromotionCouponMountedKeyAuthority.Parse(currentOnly, currentOnly.Length, Scope));
        Assert.Null(single.PreviousVersion);
        Assert.Null(single.PreviousUntil);
    }

    [Fact]
    public void Cleared_or_disposed_keys_can_never_derive_coupon_aliases()
    {
        var data = Envelope();
        var current = data.AsSpan(68, 32).ToArray();
        var previous = data.AsSpan(100, 32).ToArray();
        using var lease = new PromotionCouponKeyLease(2, 2, current, 1, previous, Grace);
        Assert.NotNull(lease.Aliases(Scope, "TEST-ONLY", Grace.AddSeconds(-1)));
        lease.Dispose();
        Assert.False(lease.HasUsableKeys(Grace.AddSeconds(-1)));
        Assert.Null(lease.Aliases(Scope, "TEST-ONLY", Grace.AddSeconds(-1)));
        Assert.All(current, b => Assert.Equal((byte)0, b));
        Assert.All(previous, b => Assert.Equal((byte)0, b));

        data.AsSpan(68, 32).Clear();
        Seal(data);
        Assert.Null(PromotionCouponMountedKeyAuthority.Parse(data, data.Length, Scope));
        data = Envelope();
        data.AsSpan(100, 32).Clear();
        Seal(data);
        Assert.Null(PromotionCouponMountedKeyAuthority.Parse(data, data.Length, Scope));
    }

    [Fact]
    public void Foreign_truncated_torn_or_ambiguous_mount_never_yields_a_key_lease()
    {
        var data = Envelope();
        Assert.Null(PromotionCouponMountedKeyAuthority.Parse(data, data.Length, new string('b', 64)));
        Assert.Null(PromotionCouponMountedKeyAuthority.Parse(data, data.Length - 1, Scope));
        Assert.Null(PromotionCouponMountedKeyAuthority.Parse(data, data.Length + 1, Scope));
        data[68] ^= 1; // torn payload
        Assert.Null(PromotionCouponMountedKeyAuthority.Parse(data, data.Length, Scope));
        var same = Envelope(same: true);
        Assert.Null(PromotionCouponMountedKeyAuthority.Parse(same, same.Length, Scope));
        var badVersion = Envelope(2);
        Assert.Null(PromotionCouponMountedKeyAuthority.Parse(badVersion, badVersion.Length, Scope));
        var badLength = Envelope(1, 1);
        Assert.Null(PromotionCouponMountedKeyAuthority.Parse(badLength, badLength.Length, Scope));
        var ambiguousAbsent = Envelope(0, 32);
        Assert.Null(PromotionCouponMountedKeyAuthority.Parse(ambiguousAbsent, ambiguousAbsent.Length, Scope));
    }
}
