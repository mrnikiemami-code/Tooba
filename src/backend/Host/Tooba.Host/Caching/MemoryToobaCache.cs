using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Tooba.BuildingBlocks;

namespace Tooba.Host.Caching;

/// <summary>
/// ارائه‌دهندهٔ درون‌فرآیندی. بین نمونه‌های Host مشترک نیست. IMemoryCache را به ماژول‌ها لو نمی‌دهد.
/// Single-flight با هماهنگی قفل‌دار per-key است تا acquire و retire به split-brain منجر نشود.
/// ناسازگاری نوع: ورود حذف می‌شود، تله‌متری type_mismatch ثبت می‌شود، و miss برمی‌گردد (نه hit-null خاموش).
/// </summary>
internal sealed class MemoryToobaCache : ICacheProvider, ICacheBatch, IDisposable
{
    internal const string ProviderName = "Memory";
    internal const string NamespaceTagPrefix = "ns:";

    private readonly MemoryCache _memory;
    private readonly CacheHostOptions _options;
    private readonly CacheInstrumentation _telemetry;
    private readonly ILogger<MemoryToobaCache> _logger;
    private readonly CacheInflightCoordinator _inflight = new();
    private readonly object _mutation = new();
    private readonly Dictionary<string, HashSet<string>> _tagToKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CacheBox> _indexed = new(StringComparer.Ordinal);
    // A process-wide fence is conservative: any invalidation prevents older factories from repopulating.
    // No unbounded per-key generation dictionary is required in Memory.
    private long _generation;
    private int _disposed;
    private sealed record MemoryFence(MemoryToobaCache Owner, CacheKey Key, long Generation) : CacheWriteFence;

    /// <summary>
    /// درز تست برای اثبات race بازنشستگی؛ در تولید null می‌ماند.
    /// </summary>
    internal Action? AfterRefCountZeroBeforeRecheckRemove
    {
        get => _inflight.AfterRefCountZeroBeforeRecheckRemove;
        set => _inflight.AfterRefCountZeroBeforeRecheckRemove = value;
    }

    /// <summary>
    /// دسترسی تست به هماهنگی inflight.
    /// </summary>
    internal CacheInflightCoordinator InflightForTests => _inflight;

    /// <summary>
    /// حافظهٔ اختصاصی فرآیند را می‌سازد تا IMemoryCache به ماژول‌های کسب‌وکار تزریق نشود.
    /// </summary>
    public MemoryToobaCache(
        IOptions<CacheHostOptions> options,
        CacheInstrumentation telemetry,
        ILogger<MemoryToobaCache> logger)
    {
        _options = options.Value;
        _memory = new MemoryCache(new MemoryCacheOptions
        {
            SizeLimit = _options.EntryCountLimit,
            CompactionPercentage = 0.25,
        });
        _telemetry = telemetry;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<T?> GetAsync<T>(CacheKey key, CancellationToken cancellationToken)
        where T : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (TryRead(key, out T? value, out var hit) && hit)
        {
            _telemetry.Hit(ProviderName, key);
            return Task.FromResult(value);
        }

        _telemetry.Miss(ProviderName, key);
        return Task.FromResult<T?>(null);
    }

    /// <inheritdoc />
    public Task SetAsync<T>(CacheKey key, T? value, CachePolicy policy, CancellationToken cancellationToken)
        where T : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        policy.EnsureBounded();
        Store(key, value, policy);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<T?> GetOrCreateAsync<T>(
        CacheKey key,
        Func<CancellationToken, Task<T?>> factory,
        CachePolicy policy,
        CancellationToken cancellationToken)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(factory);
        policy.EnsureBounded();
        cancellationToken.ThrowIfCancellationRequested();

        if (TryRead(key, out T? existing, out var hit) && hit)
        {
            _telemetry.Hit(ProviderName, key);
            return existing;
        }

        if (!_options.StampedeProtection)
        {
            _telemetry.Miss(ProviderName, key);
            return await RunFactoryAndStore(key, factory, policy, cancellationToken).ConfigureAwait(false);
        }

        var slot = _inflight.Acquire(key.Value);
        try
        {
            var entered = await slot.Gate.WaitAsync(0, cancellationToken).ConfigureAwait(false);
            if (!entered)
            {
                _telemetry.StampedeWait(ProviderName, key);
                await slot.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            }

            try
            {
                if (TryRead(key, out existing, out hit) && hit)
                {
                    _telemetry.Hit(ProviderName, key);
                    return existing;
                }

                _telemetry.Miss(ProviderName, key);
                return await RunFactoryAndStore(key, factory, policy, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                slot.Gate.Release();
            }
        }
        finally
        {
            _inflight.Release(key.Value, slot);
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<CacheKey, T?>> GetManyAsync<T>(IReadOnlyCollection<CacheKey> keys, CancellationToken token) where T : class
    {
        var result = new Dictionary<CacheKey, T?>();
        token.ThrowIfCancellationRequested();
        foreach (var key in keys.Distinct())
        {
            token.ThrowIfCancellationRequested();
            if (TryRead(key, out T? value, out var hit) && hit)
            {
                result.Add(key, value);
                _telemetry.Hit(ProviderName, key);
            }
            else _telemetry.Miss(ProviderName, key);
        }
        return Task.FromResult<IReadOnlyDictionary<CacheKey, T?>>(result);
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<CacheKey, CacheWriteFence>> CaptureWriteFencesAsync(
        IReadOnlyCollection<CacheWriteIntent> writes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var result = new Dictionary<CacheKey, CacheWriteFence>();
        lock (_mutation)
            foreach (var write in writes)
            {
                token.ThrowIfCancellationRequested();
                write.Policy.EnsureBounded();
                result.TryAdd(write.Key, new MemoryFence(this, write.Key, _generation));
            }
        return Task.FromResult<IReadOnlyDictionary<CacheKey, CacheWriteFence>>(result);
    }

    /// <inheritdoc />
    public Task SetManyAsync<T>(IReadOnlyCollection<CacheBatchWrite<T>> writes, CancellationToken token) where T : class
    {
        token.ThrowIfCancellationRequested();
        foreach (var write in writes)
        {
            token.ThrowIfCancellationRequested();
            write.Policy.EnsureBounded();
            if (write.Fence is not MemoryFence fence || !ReferenceEquals(fence.Owner, this) || fence.Key != write.Key) continue;
            if (write.Value is not null)
            {
                try
                {
                    if (JsonSerializer.SerializeToUtf8Bytes(write.Value).Length > _options.MaxEntryBytes) continue;
                }
                catch (JsonException) { continue; }
                catch (NotSupportedException) { continue; }
            }
            Store(write.Key, write.Value, write.Policy, fence.Generation);
        }
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task RemoveAsync(CacheKey key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_mutation)
        {
            _generation++;
            RemoveIndexed(key.Value);
        }
        _telemetry.Remove(ProviderName, key);
        _logger.LogInformation("Cache key removed. Namespace={Namespace} Edition={Edition}", key.Namespace, key.EditionLabel);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task InvalidateByTagAsync(string tag, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(tag))
        {
            throw new InvalidOperationException("Cache tag is required for invalidation.");
        }

        RemoveTagged(tag.Trim());
        _telemetry.Invalidation(ProviderName, "tag", "n/a");
        _logger.LogInformation("Cache tag invalidation. Category={Category}", "tag");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task InvalidateByNamespaceAsync(string ns, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(ns))
        {
            throw new InvalidOperationException("Cache namespace is required for invalidation.");
        }

        var normalized = ns.Trim().ToLowerInvariant();
        RemoveTagged(NamespaceTagPrefix + normalized);
        _telemetry.Invalidation(ProviderName, normalized, "n/a");
        _logger.LogInformation("Cache namespace invalidation. Namespace={Namespace}", normalized);
        return Task.CompletedTask;
    }

    private async Task<T?> RunFactoryAndStore<T>(
        CacheKey key,
        Func<CancellationToken, Task<T?>> factory,
        CachePolicy policy,
        CancellationToken cancellationToken)
        where T : class
    {
        var clock = Stopwatch.StartNew();
        try
        {
            long generation;
            lock (_mutation) generation = _generation;
            var created = await factory(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            Store(key, created, policy, generation);
            return created;
        }
        catch
        {
            _telemetry.FactoryFailure(ProviderName, key);
            _logger.LogWarning("Cache factory failed; result not stored. Namespace={Namespace} Edition={Edition}", key.Namespace, key.EditionLabel);
            throw;
        }
        finally
        {
            _telemetry.FactoryDuration(ProviderName, key, clock.Elapsed.TotalMilliseconds);
        }
    }

    private void Store<T>(CacheKey key, T? value, CachePolicy policy, long? generation = null) where T : class
    {
        if (value is null && !policy.CacheNull) return;
        var tags = policy.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim())
            .Append(NamespaceTagPrefix + key.Namespace).Distinct(StringComparer.Ordinal).ToArray();
        var box = new CacheBox(key, value is null ? NullSentinel.Instance : value, typeof(T), tags);
        var entry = new MemoryCacheEntryOptions { Size = 1 };
        if (value is null) entry.AbsoluteExpirationRelativeToNow = policy.NullAbsoluteExpiration;
        else
        {
            entry.AbsoluteExpirationRelativeToNow = policy.AbsoluteExpiration;
            entry.SlidingExpiration = policy.SlidingExpiration;
        }
        entry.RegisterPostEvictionCallback(OnEvicted, box);
        lock (_mutation)
        {
            if (generation.HasValue && generation != _generation) return;
            if (_indexed.TryGetValue(key.Value, out var prior)) DropTagIndex(key.Value, prior);
            _memory.Set(key.Value, box, entry);
            // Capacity may reject Set. Do not retain metadata of a rejected value.
            if (!_memory.TryGetValue(key.Value, out var stored) || !ReferenceEquals(stored, box)) return;
            _indexed[key.Value] = box;
            foreach (var tag in tags)
            {
                if (!_tagToKeys.TryGetValue(tag, out var keys)) _tagToKeys[tag] = keys = new(StringComparer.Ordinal);
                keys.Add(key.Value);
            }
        }
        _telemetry.Set(ProviderName, key);
        _logger.LogDebug("Cache set. Namespace={Namespace} Edition={Edition}", key.Namespace, key.EditionLabel);
    }

    private bool TryRead<T>(CacheKey key, out T? value, out bool hit) where T : class
    {
        value = null; hit = false;
        lock (_mutation)
        {
            if (!_memory.TryGetValue(key.Value, out var boxed) || boxed is not CacheBox box) return false;
            if (box.DeclaredType == typeof(T))
            {
                if (ReferenceEquals(box.Payload, NullSentinel.Instance)) { hit = true; return true; }
                if (box.Payload is T typed) { value = typed; hit = true; return true; }
            }
            RemoveIndexed(key.Value);
        }
        _telemetry.TypeMismatch(ProviderName, key);
        _logger.LogWarning("Cache type mismatch entry removed. Namespace={Namespace} Edition={Edition}", key.Namespace, key.EditionLabel);
        return false;
    }

    private void OnEvicted(object key, object? _, EvictionReason reason, object? state)
    {
        if (key is not string cacheKey || state is not CacheBox box) return;
        lock (_mutation) DropTagIndex(cacheKey, box);
        _telemetry.Eviction(ProviderName, box.Key);
        if (reason is EvictionReason.Capacity or EvictionReason.Expired or EvictionReason.TokenExpired)
            _logger.LogDebug("Cache eviction. Namespace={Namespace} Reason={Reason}", box.Key.Namespace, reason);
    }

    private void RemoveTagged(string tag)
    {
        lock (_mutation)
        {
            _generation++;
            if (!_tagToKeys.TryGetValue(tag, out var keys)) return;
            foreach (var cacheKey in keys.ToArray()) RemoveIndexed(cacheKey);
        }
    }

    private void RemoveIndexed(string cacheKey)
    {
        if (_indexed.TryGetValue(cacheKey, out var box)) DropTagIndex(cacheKey, box);
        _memory.Remove(cacheKey);
    }

    /// <summary>آزادسازی idempotent حتی اگر aliasهای DI دوباره Dispose شوند.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        lock (_mutation)
        {
            _memory.Dispose();
            _indexed.Clear();
            _tagToKeys.Clear();
        }
    }

    private void DropTagIndex(string cacheKey, CacheBox box)
    {
        if (!_indexed.TryGetValue(cacheKey, out var current) || !ReferenceEquals(current, box)) return;
        _indexed.Remove(cacheKey);
        foreach (var tag in box.Tags)
            if (_tagToKeys.TryGetValue(tag, out var keys))
            {
                keys.Remove(cacheKey);
                if (keys.Count == 0) _tagToKeys.Remove(tag);
            }
    }

    private sealed record CacheBox(CacheKey Key, object Payload, Type DeclaredType, string[] Tags);

    /// <summary>
    /// نشان ورود منفی صریح؛ با miss واقعی یکی نیست و بدون سیاست منفی ساخته نمی‌شود.
    /// </summary>
    private sealed class NullSentinel
    {
        /// <summary>
        /// تنها نمونهٔ نشان منفی.
        /// </summary>
        public static readonly NullSentinel Instance = new();

        private NullSentinel()
        {
        }
    }
}

/// <summary>
/// هماهنگی single-flight per-key با قفل slot و بازنشستگی فقط وقتی RefCount هنوز صفر است.
/// Gate هرگز Dispose نمی‌شود. Acquire نمی‌تواند به slot در حال retire که از dictionary حذف شده بچسبد.
/// </summary>
internal sealed class CacheInflightCoordinator
{
    private readonly ConcurrentDictionary<string, InflightSlot> _slots = new(StringComparer.Ordinal);

    /// <summary>
    /// درز تست: بین صفر شدن RefCount و بازبینی/حذف صدا زده می‌شود تا attach همزمان شبیه‌سازی شود.
    /// </summary>
    internal Action? AfterRefCountZeroBeforeRecheckRemove { get; set; }

    /// <summary>
    /// اتصال به slot فعال برای کلید؛ slot بازنشسته‌شده رد می‌شود.
    /// </summary>
    internal InflightSlot Acquire(string cacheKey)
    {
        while (true)
        {
            var slot = _slots.GetOrAdd(cacheKey, static _ => new InflightSlot());
            lock (slot.Sync)
            {
                if (slot.Retired)
                {
                    _slots.TryRemove(KeyValuePair.Create(cacheKey, slot));
                    continue;
                }

                if (!_slots.TryGetValue(cacheKey, out var current) || !ReferenceEquals(current, slot))
                {
                    continue;
                }

                slot.RefCount++;
                return slot;
            }
        }
    }

    /// <summary>
    /// آزادسازی اتصال؛ حذف dictionary فقط وقتی هیچ attach جدیدی پذیرفته نشده باشد.
    /// </summary>
    internal void Release(string cacheKey, InflightSlot slot)
    {
        lock (slot.Sync)
        {
            slot.RefCount--;
            if (slot.RefCount > 0)
            {
                return;
            }
        }

        // پنجرهٔ تعمدی برای تست race؛ در تولید معمولاً فوری است.
        AfterRefCountZeroBeforeRecheckRemove?.Invoke();

        lock (slot.Sync)
        {
            // attach جدید در پنجرهٔ بالا RefCount را بالا برده؛ slot فعال حذف نمی‌شود.
            if (slot.RefCount != 0 || slot.Retired)
            {
                return;
            }

            slot.Retired = true;
            _slots.TryRemove(KeyValuePair.Create(cacheKey, slot));
        }
    }

    /// <summary>
    /// آیا کلید هنوز در dictionary با همین نمونه است (برای تست).
    /// </summary>
    internal bool TryGet(string cacheKey, out InflightSlot? slot) => _slots.TryGetValue(cacheKey, out slot);

    /// <summary>
    /// تعداد ورودی‌های هماهنگی باقی‌مانده (برای تست نشتی).
    /// </summary>
    internal int Count => _slots.Count;
}

/// <summary>
/// شیء هماهنگی per-key؛ Gate هرگز Dispose نمی‌شود.
/// </summary>
internal sealed class InflightSlot
{
    /// <summary>قفل چرخهٔ عمر RefCount/Retire.</summary>
    public readonly object Sync = new();

    /// <summary>تعداد callers متصل.</summary>
    public int RefCount;

    /// <summary>پس از بازنشستگی دیگر attach نمی‌پذیرد.</summary>
    public bool Retired;

    /// <summary>قفل اجرای کارخانه؛ Dispose نمی‌شود.</summary>
    public readonly SemaphoreSlim Gate = new(1, 1);
}

/// <summary>
/// وقتی کش غیرفعال است همیشه miss می‌دهد. کارخانه اجرا می‌شود و چیزی ذخیره نمی‌شود تا منبع حقیقت تنها مرجع بماند.
/// قرارداد اعتبارسنجی با Memory یکسان است؛ پس از تأیید، invalidation/storage no-op است.
/// </summary>
internal sealed class DisabledToobaCache : ICacheProvider, ICacheBatch
{
    private readonly CacheInstrumentation _telemetry;
    private readonly ILogger<DisabledToobaCache> _logger;

    /// <summary>
    /// ارائه‌دهندهٔ خنثی برای Provider=None یا Enabled=false.
    /// </summary>
    public DisabledToobaCache(CacheInstrumentation telemetry, ILogger<DisabledToobaCache> logger)
    {
        _telemetry = telemetry;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<T?> GetAsync<T>(CacheKey key, CancellationToken cancellationToken)
        where T : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        _telemetry.Miss("None", key);
        return Task.FromResult<T?>(null);
    }

    /// <inheritdoc />
    public Task SetAsync<T>(CacheKey key, T? value, CachePolicy policy, CancellationToken cancellationToken)
        where T : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        policy.EnsureBounded();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<T?> GetOrCreateAsync<T>(
        CacheKey key,
        Func<CancellationToken, Task<T?>> factory,
        CachePolicy policy,
        CancellationToken cancellationToken)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(factory);
        policy.EnsureBounded();
        cancellationToken.ThrowIfCancellationRequested();
        _telemetry.Miss("None", key);
        var clock = Stopwatch.StartNew();
        try
        {
            return await factory(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            _telemetry.FactoryFailure("None", key);
            throw;
        }
        finally
        {
            _telemetry.FactoryDuration("None", key, clock.Elapsed.TotalMilliseconds);
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<CacheKey, T?>> GetManyAsync<T>(IReadOnlyCollection<CacheKey> keys, CancellationToken token) where T : class
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyDictionary<CacheKey, T?>>(new Dictionary<CacheKey, T?>());
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<CacheKey, CacheWriteFence>> CaptureWriteFencesAsync(IReadOnlyCollection<CacheWriteIntent> writes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyDictionary<CacheKey, CacheWriteFence>>(new Dictionary<CacheKey, CacheWriteFence>());
    }

    /// <inheritdoc />
    public Task SetManyAsync<T>(IReadOnlyCollection<CacheBatchWrite<T>> writes, CancellationToken token) where T : class
    {
        token.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task RemoveAsync(CacheKey key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task InvalidateByTagAsync(string tag, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(tag))
        {
            throw new InvalidOperationException("Cache tag is required for invalidation.");
        }

        _logger.LogDebug("Disabled cache ignored tag invalidation.");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task InvalidateByNamespaceAsync(string ns, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(ns))
        {
            throw new InvalidOperationException("Cache namespace is required for invalidation.");
        }

        return Task.CompletedTask;
    }
}
