using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

// One result per alias, fetched in a single bounded indexed query. The same
// stable token in both versions is valid; two distinct tokens are never ranked.
internal sealed record PromotionCouponAliasMatch(int KeyVersion, Guid TokenId)
{
    public override string ToString() => "[protected coupon match]";
}

// The caller must use the trusted canonical economic-scope hash, never a client namespace.
// No key material belongs in configuration snapshots, EF rows or this value object.
internal sealed class PromotionCouponLookupAlias(int keyVersion, byte[] digest)
{
    internal int KeyVersion { get; } = keyVersion;
    // Only the protected persistence adapter may read this (parameterized query, sensitive logging off).
    internal ReadOnlySpan<byte> Digest => digest;
    public override string ToString() => "[redacted coupon alias]";
}

// REQ-13: one current key and at most one previous key; no historical-key scanning.
// The caller obtains the keys from the trusted, generation-fenced external key provider.
// This primitive does not provision keys, accept a default key, or authorize issuance.
internal static class PromotionCouponLookupKeys
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static ReadOnlySpan<byte> Domain => "tooba.promotion.coupon.lookup.v1"u8;

    // Secret mount mistakes must not turn an empty/zero-filled key into an effective default.
    internal static bool HasKeyMaterial(ReadOnlySpan<byte> key)
    {
        if (key.Length is < 32 or > 64) return false;
        byte any = 0;
        foreach (var value in key) any |= value;
        return any != 0;
    }

    internal static PromotionCouponLookupAlias? Create(string scopeHash, string? raw, int keyVersion,
        ReadOnlySpan<byte> key)
    {
        if (keyVersion <= 0 || !HasKeyMaterial(key) || !CampaignCanonicalWriter.IsFingerprint(scopeHash)
            || !TryCanonical(raw, out var canonical)) return null;

        // Domain (fixed), big-endian version, 32-byte scope hash, big-endian
        // byte length, strict UTF-8 canonical code. A 64 UTF-16-unit input
        // requires at most 192 UTF-8 bytes. No concatenation of secrets.
        Span<byte> data = stackalloc byte[Domain.Length + 4 + 32 + 4 + 192];
        try
        {
            Domain.CopyTo(data);
            var tail = data[Domain.Length..];
            BinaryPrimitives.WriteInt32BigEndian(tail, keyVersion);
            Convert.FromHexString(scopeHash).CopyTo(tail[4..36]);
            int length = Utf8.GetBytes(canonical.AsSpan(), tail[40..]);
            BinaryPrimitives.WriteInt32BigEndian(tail[36..40], length);
            return new(keyVersion, HMACSHA256.HashData(key, data[..(Domain.Length + 40 + length)]));
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    // Existing authoring is limited to 64 UTF-16 units; S11 DB also prohibits whitespace
    // and requires uppercase. Reject rather than silently removing request whitespace.
    // No Unicode normalization/folding beyond the existing authoring normalizer.
    private static bool TryCanonical(string? raw, out string canonical)
    {
        canonical = "";
        if (raw is not { Length: >= 1 and <= 64 }
            || raw.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return false;
        try { _ = Utf8.GetByteCount(raw); }
        catch (EncoderFallbackException) { return false; }
        var value = CampaignContractRules.NormalizeCouponCode(raw);
        if (value is not { Length: >= 1 and <= 64 }
            || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return false;
        canonical = value;
        return true;
    }

    // No match and ambiguity both deny. The adapter must separately raise a
    // protected, identifier-free integrity alert on inconsistent results.
    internal static Guid? ResolveUnique(IReadOnlyList<PromotionCouponLookupAlias> aliases,
        IReadOnlyList<PromotionCouponAliasMatch> matches)
    {
        if (aliases.Count is < 1 or > 2 || matches.Count is < 1 or > 2
            || matches.Any(m => m is null || m.TokenId == Guid.Empty
                || !aliases.Any(a => a.KeyVersion == m.KeyVersion))
            || matches.Select(m => m.KeyVersion).Distinct().Count() != matches.Count
            || matches.Select(m => m.TokenId).Distinct().Count() != 1) return null;
        return matches[0].TokenId;
    }

    // Rotation is end-exclusive. An inconsistent or missing active previous key
    // fails the entire lookup; querying only one alias could miss an ambiguity.
    internal static IReadOnlyList<PromotionCouponLookupAlias>? Lookup(string scopeHash, string? raw,
        int currentVersion, ReadOnlySpan<byte> currentKey, int? previousVersion,
        ReadOnlySpan<byte> previousKey, DateTimeOffset? previousUntil, DateTimeOffset now)
    {
        if (previousVersion.HasValue != previousUntil.HasValue
            || previousVersion is <= 0 || previousVersion >= currentVersion
            || (previousVersion is null && !previousKey.IsEmpty)) return null;
        var current = Create(scopeHash, raw, currentVersion, currentKey);
        if (current is null) return null;
        if (previousVersion is null || now >= previousUntil!.Value) return [current];
        var previous = Create(scopeHash, raw, previousVersion.Value, previousKey);
        return previous is null ? null : [current, previous];
    }
}
