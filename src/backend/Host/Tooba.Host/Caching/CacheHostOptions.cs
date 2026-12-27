using Microsoft.Extensions.Options;

namespace Tooba.Host.Caching;

/// <summary>تنظیمات کش فرآیند؛ مرز Tenant قابل خاموش کردن نیست.</summary>
internal sealed class CacheHostOptions
{
    /// <summary>غیرفعال‌سازی پیش از انتخاب ارائه‌دهنده.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>نام provider ثبت‌شده.</summary>
    public string Provider { get; set; } = "Memory";
    /// <summary>سقف تعداد ورودی Memory.</summary>
    public long EntryCountLimit { get; set; } = 10_000;
    /// <summary>هماهنگی تک‌فرآیندی بارگذاری.</summary>
    public bool StampedeProtection { get; set; } = true;
    /// <summary>سقف بایت ورودی دسته‌ای.</summary>
    public int MaxEntryBytes { get; set; } = 256 * 1024;
    /// <summary>TTL مطلق داده ثابت batch، پیش از jitter.</summary>
    public int BatchAbsoluteExpirationMinutes { get; set; } = 30;
}

/// <summary>اعتبارسنجی بدون ساخت backend یا اتصال شبکه؛ فقط descriptor انتخاب‌شده.</summary>
internal sealed class CacheOptionsValidator(IEnumerable<CacheProviderDescriptor> providers) : IValidateOptions<CacheHostOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, CacheHostOptions options)
    {
        if (options.EntryCountLimit <= 0 || options.MaxEntryBytes is <= 0 or > 16 * 1024 * 1024
            || options.BatchAbsoluteExpirationMinutes is < 1 or > 1440)
            return ValidateOptionsResult.Fail("Invalid Tooba:Cache capacity or expiration.");
        var selected = options.Enabled ? options.Provider?.Trim() ?? "" : "None";
        var matches = providers.Where(p => p.Name.Equals(selected, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1)
            return ValidateOptionsResult.Fail("Tooba:Cache:Provider must name exactly one registered cache provider.");
        return matches[0].ValidateSelected(options);
    }
}
