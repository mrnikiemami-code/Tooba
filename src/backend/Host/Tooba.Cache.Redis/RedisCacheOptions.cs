using StackExchange.Redis;

namespace Tooba.Cache.Redis;

/// <summary>تنظیمات اختیاری Redis؛ فقط provider منتخب اعتبارسنجی و ساخته می‌شود.</summary>
public sealed class RedisCacheOptions
{
    /// <summary>اتصال از secret؛ در لاگ و متریک قرار نمی‌گیرد.</summary>
    public string? ConnectionString { get; set; }
    /// <summary>حد انتظار مستقل عملیات کش.</summary>
    public int OperationTimeoutMs { get; set; } = 100;
    /// <summary>تعداد خطای متوالی تا باز شدن مدار.</summary>
    public int FailureThreshold { get; set; } = 3;
    /// <summary>مدت bypass قبل از یک probe.</summary>
    public int BreakSeconds { get; set; } = 15;
    /// <summary>اندازه حداکثر هر بخش pipeline.</summary>
    public int BatchSize { get; set; } = 128;

    /// <summary>اعتبارسنجی بدون I/O و بدون نمایش secret.</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString)) return "Selected Redis requires Tooba:Cache:Redis:ConnectionString.";
        if (OperationTimeoutMs is < 1 or > 10000 || FailureThreshold is < 1 or > 100
            || BreakSeconds is < 1 or > 3600 || BatchSize is < 1 or > 1024)
            return "Invalid Tooba:Cache:Redis limits.";
        try
        {
            return ConfigurationOptions.Parse(ConnectionString).EndPoints.Count == 0 ? "Redis endpoint is required." : null;
        }
        catch (ArgumentException) { return "Invalid Redis connection configuration."; }
        catch (FormatException) { return "Invalid Redis connection configuration."; }
    }

    internal ConfigurationOptions Connection()
    {
        if (Validate() is { } error) throw new InvalidOperationException(error);
        var config = ConfigurationOptions.Parse(ConnectionString!);
        config.AbortOnConnectFail = false;
        config.AsyncTimeout = OperationTimeoutMs;
        config.SyncTimeout = OperationTimeoutMs;
        // The caller additionally bounds its wait; a still-running shared connection attempt is reused.
        config.ConnectTimeout = Math.Max(OperationTimeoutMs, 1000);
        return config;
    }
}
