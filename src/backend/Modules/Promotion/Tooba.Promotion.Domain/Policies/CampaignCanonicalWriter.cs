using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>One invocation shares the existing S13 technical work/byte budget across preparation and composition.</summary>
public interface ICampaignCompositionWorkBudget
{
    /// <summary>بودجه فنی کار را مصرف می‌کند.</summary>
    void ChargeWork(long amount);
    /// <summary>بودجه فنی حجم داده را مصرف می‌کند.</summary>
    void ChargePayload(long bytes);
    /// <summary>هزینه کار حاصل از حاصل‌ضرب اندازه‌ها را کنترل می‌کند.</summary>
    void ChargeProduct(long left, long right);
}

/// <summary>Technical exhaustion of the shared invocation budget; no partial decision is valid.</summary>
public class CampaignCompositionBudgetExceededException : Exception { }

/// <summary>Canonical v1 typed UTF-8 token encoding. Field order is defined by each domain-specific writer.
/// Strings use a byte-length prefix. Null, empty, zero, and each token type have distinct encodings.
/// No ambient culture, current clock, serializers, runtime object types or delimiter escaping.</summary>
public sealed class CampaignCanonicalWriter : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly ICampaignCompositionWorkBudget budget;
    private readonly CancellationToken token;
    private bool completed;

    /// <summary>Start a bounded canonical fingerprint with a domain separator.</summary>
    public CampaignCanonicalWriter(string domain, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        this.budget = budget ?? throw new ArgumentNullException(nameof(budget));
        this.token = token;
        try
        {
            Text(domain);
            Number(1); // Canonical schema version.
        }
        catch { hash.Dispose(); throw; }
    }

    /// <summary>Append canonical nullable text.</summary>
    public void Text(string? value)
    {
        token.ThrowIfCancellationRequested();
        if (value is null) { Bytes("N\n"); return; }
        // Count and charge before encoding the value. No unbounded aggregate JSON buffer.
        var length = Utf8.GetByteCount(value);
        Bytes("S" + length.ToString(CultureInfo.InvariantCulture) + ":");
        Bytes(value, length);
        Bytes("\n");
    }

    /// <summary>Append a canonical nullable integer.</summary>
    public void Number(long? value) =>
        Bytes(value is null ? "N\n" : "I" + value.Value.ToString(CultureInfo.InvariantCulture) + "\n");

    /// <summary>Append a canonical boolean.</summary>
    public void Flag(bool value) => Bytes(value ? "B1\n" : "B0\n");

    /// <summary>The bound selected benefit identity.</summary>
    public void Id(Guid? value)
    {
        if (value == Guid.Empty) Invalid();
        Bytes(value is null ? "N\n" : "G" + value.Value.ToString("N") + "\n");
    }

    /// <summary>Append a canonical UTC timestamp.</summary>
    public void Time(DateTimeOffset? value)
    {
        // PostgreSQL timestamp precision is one microsecond. Require the material to
        // already use that precision; never silently round an accepted expiry.
        if (value is { } date && date.UtcTicks % 10 != 0) Invalid();
        Bytes(value is null ? "N\n" : "T" + (value.Value.UtcTicks / 10).ToString(CultureInfo.InvariantCulture) + "\n");
    }

    internal void Quantity(decimal value, int precision)
    {
        if (!CampaignQuantity.TryToScaled(value, precision, out var scaled, allowZero: true)) Invalid();
        Number(precision);
        Number(scaled);
    }

    /// <summary>Append a canonical economic scope.</summary>
    public void Scope(CampaignPolicyScope scope)
    {
        if (scope is null || !scope.IsValid) Invalid();
        Text(scope.DeploymentId);
        Number(scope.Edition == ToobaEdition.Marketplace ? 1 : 2);
        Text(scope.TenantId);
        Id(scope.StoreId);
        Text(scope.Market);
    }

    /// <summary>Order and validate a unique set of canonical rows.</summary>
    public T[] SortedUnique<T, TKey>(IReadOnlyList<T> rows, Func<T, TKey> key, IComparer<TKey> comparer)
        where TKey : notnull
    {
        if (rows is null) Invalid();
        token.ThrowIfCancellationRequested();
        // Charge a worst-case sort allowance before copying or creating keys.
        var n = rows.Count;
        var comparisons = n <= 1 ? 1 : 2 * (1 + (int)Math.Ceiling(Math.Log2(n)));
        budget.ChargeProduct(n, comparisons);
        var sorted = rows.Take(n == int.MaxValue ? int.MaxValue : n + 1).ToArray();
        if (sorted.Length != n || sorted.Any(x => x is null)) Invalid();
        Array.Sort(sorted, (a, b) => comparer.Compare(key(a), key(b)));
        // Array.Sort wraps comparer exceptions; preserve cancellation at its boundaries.
        token.ThrowIfCancellationRequested();
        for (var i = 1; i < sorted.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (comparer.Compare(key(sorted[i - 1]), key(sorted[i])) == 0) Invalid();
        }
        Number(n);
        return sorted;
    }

    /// <summary>Charge the bounded work budget for row traversal.</summary>
    public void ChargeRows(int left, int right)
    {
        token.ThrowIfCancellationRequested();
        budget.ChargeWork((long)left + right);
    }

    internal void ChargeProductRows(int left, int right)
    {
        token.ThrowIfCancellationRequested();
        budget.ChargeProduct(left, right);
    }

    internal void OrderedCount(int count)
    {
        if (count < 0) Invalid();
        budget.ChargeWork(count);
        Number(count);
    }

    /// <summary>Complete the canonical fingerprint.</summary>
    public string Complete()
    {
        token.ThrowIfCancellationRequested();
        if (completed) throw new InvalidOperationException("promotion.canonical_writer_completed");
        completed = true;
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private void Bytes(string value, int? byteCount = null)
    {
        token.ThrowIfCancellationRequested();
        if (completed) throw new InvalidOperationException("promotion.canonical_writer_completed");
        budget.ChargeWork(1);
        int count = byteCount ?? Utf8.GetByteCount(value);
        budget.ChargePayload(count);
        // Most canonical tokens are short IDs, integers and digests. Encode directly
        // into a fixed-size stack buffer instead of allocating a byte[] per token.
        // Large owner references use one bounded rental, returned even on failure.
        const int stackLimit = 256;
        if (count <= stackLimit)
        {
            Span<byte> bytes = stackalloc byte[stackLimit];
            int written = Utf8.GetBytes(value.AsSpan(), bytes);
            hash.AppendData(bytes[..written]);
            return;
        }
        var rented = ArrayPool<byte>.Shared.Rent(count);
        try
        {
            int written = Utf8.GetBytes(value.AsSpan(), rented.AsSpan(0, count));
            hash.AppendData(rented.AsSpan(0, written));
        }
        finally { ArrayPool<byte>.Shared.Return(rented, clearArray: true); }
    }

    /// <summary>Check the exact canonical fingerprint format.</summary>
    public static bool IsFingerprint(string? value) => value is { Length: 64 }
        && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    internal static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CheckoutV2Invalid);

    /// <inheritdoc />
    public void Dispose() => hash.Dispose();
}
