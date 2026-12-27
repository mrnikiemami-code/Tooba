using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StackExchange.Redis;
using Tooba.BuildingBlocks;

namespace Tooba.Cache.Redis;

/// <summary>کش اختیاری Redis با pipeline، ابطال نسلی و fallback بدون تکرار factory.</summary>
public sealed class RedisToobaCache : ICacheProvider, ICacheBatch, IDisposable
{
    private const string Provider = "Redis";
    // All keys for this adapter use one cluster hash slot so multi-key reads and fencing scripts
    // are atomic even on a clustered endpoint. No business scope or secret enters physical keys.
    private const string Prefix = "tooba:{cache-v1}:";
    private const string WriteScript = """
        for i=2,#KEYS do
          if redis.call('GET',KEYS[i]) ~= ARGV[i+1] then return 0 end
        end
        redis.call('PSETEX',KEYS[1],ARGV[2],ARGV[1])
        return 1
        """;
    private const string DeleteIfSame = """
        if redis.call('GET',KEYS[1]) == ARGV[1] then return redis.call('DEL',KEYS[1]) end
        return 0
        """;
    private const string SlideIfSame = """
        if redis.call('GET',KEYS[1]) == ARGV[1] then return redis.call('PEXPIRE',KEYS[1],ARGV[2]) end
        return 0
        """;
    private const string RemoveScript = """
        redis.call('SET',KEYS[2],ARGV[1],'PX',ARGV[2])
        redis.call('DEL',KEYS[1])
        return 1
        """;
    private static readonly TimeSpan KeyGenerationLifetime = TimeSpan.FromDays(2);
    private readonly RedisCacheOptions _options;
    private readonly ICacheObserver _observer;
    private readonly bool _stampede;
    private readonly int _maxBytes;
    private readonly RedisCacheConnection _connection;
    private readonly ConcurrentDictionary<(CacheKey Key, Type Type, string Generation), TaskCompletionSource<object?>> _inflight = new();

    private sealed record RedisFence(RedisToobaCache Owner, CacheKey Key, Dictionary<string, string> Generations) : CacheWriteFence;
    private sealed record Envelope(int Format, string Type, bool IsNull, long? AbsoluteUtcTicks, long? SlidingMs,
        Dictionary<string, string> Generations, JsonElement? Payload);
    private sealed record Candidate(CacheKey Key, RedisValue Raw, Envelope Envelope);
    private sealed record Maintenance(CacheKey Key, RedisValue Raw, long? SlideMs);
    private sealed record ReadResult<T>(Dictionary<CacheKey, T?> Hits, List<Maintenance> Maintenance) where T : class;

    /// <summary>ساخت lazy؛ اتصال در اولین عملیات cache و نه startup برقرار می‌شود.</summary>
    public RedisToobaCache(RedisCacheOptions options, ICacheObserver observer, bool stampedeProtection, int maxEntryBytes)
    {
        if (maxEntryBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxEntryBytes));
        _options = options;
        _observer = observer;
        _stampede = stampedeProtection;
        _maxBytes = maxEntryBytes;
        _connection = new(options);
    }

    /// <inheritdoc />
    public async Task<T?> GetAsync<T>(CacheKey key, CancellationToken cancellationToken) where T : class =>
        (await GetManyAsync<T>([key], cancellationToken).ConfigureAwait(false)).GetValueOrDefault(key);

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<CacheKey, T?>> GetManyAsync<T>(IReadOnlyCollection<CacheKey> keys, CancellationToken token) where T : class
    {
        token.ThrowIfCancellationRequested();
        var result = new Dictionary<CacheKey, T?>();
        foreach (var chunk in keys.Distinct().Chunk(_options.BatchSize))
        {
            var read = await _connection.TryAsync<ReadResult<T>?>(db => ReadChunkAsync<T>(db, chunk), null, token).ConfigureAwait(false);
            foreach (var key in chunk)
            {
                if (read is not null && read.Hits.TryGetValue(key, out var value))
                {
                    result.Add(key, value);
                    _observer.Hit(Provider, key);
                }
                else _observer.Miss(Provider, key);
            }
            // Cleanup/slide is best-effort and cannot turn a proven hit into a miss on failure.
            if (read is { Maintenance.Count: > 0 })
                await _connection.TryAsync(async db =>
                {
                    var tasks = read.Maintenance.Select(m => m.SlideMs is long ttl
                        ? db.ScriptEvaluateAsync(SlideIfSame, [ValueKey(m.Key)], [m.Raw, ttl])
                        : db.ScriptEvaluateAsync(DeleteIfSame, [ValueKey(m.Key)], [m.Raw])).ToArray();
                    await Task.WhenAll(tasks).ConfigureAwait(false);
                    return true;
                }, false, token).ConfigureAwait(false);
        }
        return result;
    }

    private async Task<ReadResult<T>?> ReadChunkAsync<T>(IDatabase db, CacheKey[] keys) where T : class
    {
        var raw = await db.StringGetAsync(keys.Select(ValueKey).ToArray()).ConfigureAwait(false);
        var candidates = new List<Candidate>();
        var maintenance = new List<Maintenance>();
        var hits = new Dictionary<CacheKey, T?>();
        for (var i = 0; i < keys.Length; i++)
        {
            if (raw[i].IsNull) continue;
            Envelope? envelope = null;
            try
            {
                var bytes = (byte[]?)raw[i];
                if (bytes is { Length: > 0 } && bytes.Length <= _maxBytes)
                    envelope = JsonSerializer.Deserialize<Envelope>(bytes);
            }
            catch (JsonException) { }
            catch (NotSupportedException) { }
            if (!ValidEnvelope<T>(keys[i], envelope))
            {
                _observer.TypeMismatch(Provider, keys[i]);
                maintenance.Add(new(keys[i], raw[i], null));
                continue;
            }
            candidates.Add(new(keys[i], raw[i], envelope!));
        }
        // Payload first, then all distinct generation tokens. Missing metadata is a miss, never a default generation.
        var metaKeys = candidates.SelectMany(c => c.Envelope.Generations.Keys).Distinct(StringComparer.Ordinal).ToArray();
        var current = await ReadMetadataAsync(db, metaKeys).ConfigureAwait(false);
        foreach (var c in candidates)
        {
            var envelope = c.Envelope;
            var now = DateTimeOffset.UtcNow.UtcTicks;
            if (envelope.AbsoluteUtcTicks is long absolute && absolute <= now
                || envelope.Generations.Any(g => !current.TryGetValue(g.Key, out var token) || token.IsNull || token.ToString() != g.Value))
            {
                maintenance.Add(new(c.Key, c.Raw, null));
                continue;
            }
            T? value = null;
            try
            {
                if (!envelope.IsNull)
                {
                    value = envelope.Payload!.Value.Deserialize<T>();
                    if (value is null) throw new JsonException("Invalid cache value.");
                }
            }
            catch (JsonException)
            {
                maintenance.Add(new(c.Key, c.Raw, null));
                _observer.TypeMismatch(Provider, c.Key);
                continue;
            }
            catch (NotSupportedException)
            {
                maintenance.Add(new(c.Key, c.Raw, null));
                _observer.TypeMismatch(Provider, c.Key);
                continue;
            }
            hits.Add(c.Key, value);
            if (envelope.SlidingMs is long sliding)
            {
                var remaining = envelope.AbsoluteUtcTicks is long deadline
                    ? (deadline - now) / TimeSpan.TicksPerMillisecond : sliding;
                if (Math.Min(sliding, remaining) > 0) maintenance.Add(new(c.Key, c.Raw, Math.Min(sliding, remaining)));
            }
        }
        return new(hits, maintenance);
    }

    private static bool ValidEnvelope<T>(CacheKey key, Envelope? envelope) where T : class
    {
        if (envelope is null || envelope.Format != 1 || envelope.Type != TypeId<T>()
            || envelope.Generations is null || envelope.Generations.Count is < 2 or > 66
            || !envelope.Generations.ContainsKey(NamespaceKey(key.Namespace))
            || !envelope.Generations.ContainsKey(KeyGenerationKey(key))
            || envelope.Generations.Any(g => !ValidGenerationKey(key, g.Key) || !Guid.TryParseExact(g.Value, "N", out _))
            || envelope.AbsoluteUtcTicks is null && envelope.SlidingMs is null
            || envelope.AbsoluteUtcTicks is <= 0 || envelope.AbsoluteUtcTicks > DateTimeOffset.MaxValue.UtcTicks
            || envelope.SlidingMs is <= 0) return false;
        return envelope.IsNull
            ? envelope.Payload is null && envelope.AbsoluteUtcTicks is not null && envelope.SlidingMs is null
            : envelope.Payload is { } payload && payload.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<CacheKey, CacheWriteFence>> CaptureWriteFencesAsync(
        IReadOnlyCollection<CacheWriteIntent> writes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var result = new Dictionary<CacheKey, CacheWriteFence>();
        foreach (var chunk in writes.DistinctBy(w => w.Key).Chunk(_options.BatchSize))
        {
            var intents = new Dictionary<CacheKey, string[]>();
            foreach (var write in chunk)
            {
                write.Policy.EnsureBounded();
                var keys = MetadataKeys(write.Key, write.Policy);
                if (keys.Length <= 66) intents.Add(write.Key, keys);
            }
            if (intents.Count == 0) continue;
            var names = intents.Values.SelectMany(x => x).Distinct(StringComparer.Ordinal).ToArray();
            var generations = await _connection.TryAsync<Dictionary<string, RedisValue>?>(async db =>
            {
                var values = await ReadMetadataAsync(db, names).ConfigureAwait(false);
                var missing = names.Where(n => values[n].IsNull).ToArray();
                // Every missing token is initialized atomically with fresh randomness, never zero.
                foreach (var part in missing.Chunk(_options.BatchSize))
                {
                    var pending = part.Select(n => db.StringSetAsync(n, Guid.NewGuid().ToString("N"),
                        n.StartsWith(Prefix + "k:", StringComparison.Ordinal) ? KeyGenerationLifetime : null,
                        when: When.NotExists)).ToArray();
                    await Task.WhenAll(pending).ConfigureAwait(false);
                }
                return missing.Length == 0 ? values : await ReadMetadataAsync(db, names).ConfigureAwait(false);
            }, null, token).ConfigureAwait(false);
            if (generations is null) continue;
            foreach (var (key, namesForKey) in intents)
                if (namesForKey.All(n => !generations[n].IsNull && Guid.TryParseExact(generations[n].ToString(), "N", out _)))
                    result[key] = new RedisFence(this, key, namesForKey.ToDictionary(n => n, n => generations[n].ToString(), StringComparer.Ordinal));
        }
        return result;
    }

    private async Task<Dictionary<string, RedisValue>> ReadMetadataAsync(IDatabase db, string[] names)
    {
        var chunks = names.Chunk(_options.BatchSize).ToArray();
        var pending = chunks.Select(c => db.StringGetAsync(c.Select(n => (RedisKey)n).ToArray())).ToArray();
        var values = await Task.WhenAll(pending).ConfigureAwait(false);
        var result = new Dictionary<string, RedisValue>(StringComparer.Ordinal);
        for (var i = 0; i < chunks.Length; i++)
            for (var j = 0; j < chunks[i].Length; j++) result.Add(chunks[i][j], values[i][j]);
        return result;
    }

    /// <inheritdoc />
    public async Task SetManyAsync<T>(IReadOnlyCollection<CacheBatchWrite<T>> writes, CancellationToken token) where T : class
    {
        token.ThrowIfCancellationRequested();
        foreach (var chunk in writes.DistinctBy(w => w.Key).Chunk(_options.BatchSize))
        {
            var commands = new List<(CacheKey Key, RedisKey[] Keys, RedisValue[] Args)>();
            foreach (var write in chunk)
            {
                token.ThrowIfCancellationRequested();
                write.Policy.EnsureBounded();
                if (write.Fence is not RedisFence fence || !ReferenceEquals(fence.Owner, this) || fence.Key != write.Key
                    || !fence.Generations.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(MetadataKeys(write.Key, write.Policy))
                    || write.Value is null && !write.Policy.CacheNull) continue;
                try
                {
                    var now = DateTimeOffset.UtcNow;
                    var absolute = write.Value is null ? write.Policy.NullAbsoluteExpiration : write.Policy.AbsoluteExpiration;
                    var sliding = write.Value is null ? null : write.Policy.SlidingExpiration;
                    var deadline = absolute is { } duration ? now.Add(duration).UtcTicks : (long?)null;
                    var slideMs = sliding is { } slide ? Math.Max(1L, (long)slide.TotalMilliseconds) : (long?)null;
                    var ttl = Math.Max(1L, (long)Math.Min(absolute?.TotalMilliseconds ?? long.MaxValue, slideMs ?? long.MaxValue));
                    var envelope = new Envelope(1, TypeId<T>(), write.Value is null, deadline, slideMs, fence.Generations,
                        write.Value is null ? null : JsonSerializer.SerializeToElement(write.Value));
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(envelope);
                    if (bytes.Length > _maxBytes) continue;
                    RedisKey[] redisKeys = [ValueKey(write.Key), .. fence.Generations.Keys.Select(n => (RedisKey)n)];
                    RedisValue[] args = [bytes, ttl, .. fence.Generations.Values.Select(v => (RedisValue)v)];
                    commands.Add((write.Key, redisKeys, args));
                }
                catch (JsonException) { }
                catch (NotSupportedException) { }
                catch (ArgumentOutOfRangeException) { }
            }
            if (commands.Count == 0) continue;
            var stored = await _connection.TryAsync<RedisResult[]?>(db =>
                Task.WhenAll(commands.Select(c => db.ScriptEvaluateAsync(WriteScript, c.Keys, c.Args))), null, token).ConfigureAwait(false);
            if (stored is not null)
                for (var i = 0; i < stored.Length; i++)
                    if ((long)stored[i] == 1) _observer.Set(Provider, commands[i].Key);
        }
    }

    /// <inheritdoc />
    public async Task SetAsync<T>(CacheKey key, T? value, CachePolicy policy, CancellationToken cancellationToken) where T : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        policy.EnsureBounded();
        if (value is null && !policy.CacheNull) return;
        var fences = await CaptureWriteFencesAsync([new(key, policy)], cancellationToken).ConfigureAwait(false);
        if (fences.TryGetValue(key, out var fence))
            await SetManyAsync<T>([new(key, value, policy, fence)], cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<T?> GetOrCreateAsync<T>(CacheKey key, Func<CancellationToken, Task<T?>> factory, CachePolicy policy,
        CancellationToken cancellationToken) where T : class
    {
        ArgumentNullException.ThrowIfNull(factory);
        policy.EnsureBounded();
        var token = cancellationToken;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var existing = await GetManyAsync<T>([key], token).ConfigureAwait(false);
            if (existing.TryGetValue(key, out var hit)) return hit;
            // A caller arriving after invalidation must not join a factory admitted by
            // the old generation, even if that factory is still running on this process.
            // Without a trusted fence (outage), run the source directly and don't publish or store.
            var fences = await CaptureWriteFencesAsync([new(key, policy)], token).ConfigureAwait(false);
            var fence = fences.GetValueOrDefault(key) as RedisFence;
            if (!_stampede || fence is null)
                return await LoadAndStoreAsync(key, factory, policy, fence, null, token).ConfigureAwait(false);
            var generation = Hash(string.Join("|", fence.Generations.OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => g.Key + "=" + g.Value)));
            var identity = (key, typeof(T), generation);
            var own = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var active = _inflight.GetOrAdd(identity, own);
            if (!ReferenceEquals(active, own))
            {
                _observer.StampedeWait(Provider, key);
                try { return (T?)await active.Task.WaitAsync(token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested && active.Task.IsCanceled) { continue; }
            }
            try
            {
                existing = await GetManyAsync<T>([key], token).ConfigureAwait(false);
                if (existing.TryGetValue(key, out hit)) { own.TrySetResult(hit); return hit; }
                return await LoadAndStoreAsync(key, factory, policy, fence, own, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                _inflight.TryRemove(new KeyValuePair<(CacheKey, Type, string), TaskCompletionSource<object?>>(identity, own));
                own.TrySetCanceled(token);
                throw;
            }
            catch (Exception ex)
            {
                if (own.TrySetException(ex)) _ = own.Task.Exception;
                throw;
            }
            finally { _inflight.TryRemove(new KeyValuePair<(CacheKey, Type, string), TaskCompletionSource<object?>>(identity, own)); }
        }
    }

    private async Task<T?> LoadAndStoreAsync<T>(CacheKey key, Func<CancellationToken, Task<T?>> factory, CachePolicy policy,
        RedisFence? fence, TaskCompletionSource<object?>? publish, CancellationToken token) where T : class
    {
        var clock = Stopwatch.StartNew();
        T? value;
        try { value = await factory(token).ConfigureAwait(false); }
        catch { _observer.FactoryFailure(Provider, key); throw; }
        finally { _observer.FactoryDuration(Provider, key, clock.Elapsed.TotalMilliseconds); }
        token.ThrowIfCancellationRequested();
        publish?.TrySetResult(value);
        if (fence is not null)
            await SetManyAsync<T>([new(key, value, policy, fence)], token).ConfigureAwait(false);
        return value;
    }

    /// <inheritdoc />
    public async Task RemoveAsync(CacheKey key, CancellationToken cancellationToken)
    {
        var result = await _connection.TryAsync<RedisResult?>(async db => await db.ScriptEvaluateAsync(RemoveScript,
            [ValueKey(key), KeyGenerationKey(key)], [Guid.NewGuid().ToString("N"), (long)KeyGenerationLifetime.TotalMilliseconds])
            .ConfigureAwait(false), null, cancellationToken).ConfigureAwait(false);
        if (result is not null) _observer.Remove(Provider, key);
    }

    /// <inheritdoc />
    public async Task InvalidateByTagAsync(string tag, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(tag)) throw new InvalidOperationException("Cache tag is required for invalidation.");
        if (await RotateAsync(TagKey(tag.Trim()), cancellationToken).ConfigureAwait(false))
            _observer.Invalidation(Provider, "tag", "n/a");
    }

    /// <inheritdoc />
    public async Task InvalidateByNamespaceAsync(string ns, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(ns)) throw new InvalidOperationException("Cache namespace is required for invalidation.");
        var normalized = ns.Trim().ToLowerInvariant();
        if (await RotateAsync(NamespaceKey(normalized), cancellationToken).ConfigureAwait(false))
            _observer.Invalidation(Provider, normalized, "n/a");
    }

    private Task<bool> RotateAsync(string key, CancellationToken token) =>
        _connection.TryAsync(db => db.StringSetAsync(key, Guid.NewGuid().ToString("N")), false, token);

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string TypeId<T>() => Hash(typeof(T).AssemblyQualifiedName ?? typeof(T).FullName ?? typeof(T).Name);
    private static RedisKey ValueKey(CacheKey key) => Prefix + "v:" + Hash(key.Value);
    private static string KeyGenerationKey(CacheKey key) => Prefix + "k:" + Hash(key.Value);
    private static string NamespaceKey(string ns) => Prefix + "n:" + Hash(ns);
    private static string TagKey(string tag) => Prefix + "t:" + Hash(tag);
    private static string[] MetadataKeys(CacheKey key, CachePolicy policy) =>
        policy.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => TagKey(t.Trim()))
            .Append(NamespaceKey(key.Namespace)).Append(KeyGenerationKey(key)).Distinct(StringComparer.Ordinal).ToArray();
    private static bool ValidGenerationKey(CacheKey key, string name) =>
        name == NamespaceKey(key.Namespace) || name == KeyGenerationKey(key)
        || name.StartsWith(Prefix + "t:", StringComparison.Ordinal) && name.Length == Prefix.Length + 2 + 64
            && name.AsSpan(Prefix.Length + 2).ToString().All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');

    /// <summary>آزادسازی idempotent اتصال تنبل.</summary>
    public void Dispose() => _connection.Dispose();
}
