using Microsoft.Extensions.Options;
using Tooba.BuildingBlocks;

namespace Tooba.Host.Caching;

/// <summary>توصیف ایستا؛ validator هیچ provider یا options دیگری را resolve نمی‌کند.</summary>
internal sealed record CacheProviderDescriptor(string Name,
    Func<CacheHostOptions, ValidateOptionsResult> ValidateSelected, Func<IServiceProvider, CacheHostOptions, ICacheProvider> Factory);

/// <summary>ثبت یک backend انتخابی در composition root؛ ماژول فقط قرارداد عمومی را می‌بیند.</summary>
internal static class CacheRegistration
{
    /// <summary>ثبت ارائه‌دهنده قابل تعویض بدون ساخت اتصال.</summary>
    public static IServiceCollection AddToobaCacheProvider(this IServiceCollection services, string name,
        Func<CacheHostOptions, ValidateOptionsResult> validateSelected, Func<IServiceProvider, CacheHostOptions, ICacheProvider> factory)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Cache provider name is required.", nameof(name));
        ArgumentNullException.ThrowIfNull(validateSelected);
        ArgumentNullException.ThrowIfNull(factory);
        name = name.Trim();
        if (services.Any(d => d.ServiceType == typeof(CacheProviderDescriptor)
            && d.ImplementationInstance is CacheProviderDescriptor p && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Duplicate cache provider registration.");
        services.AddSingleton(new CacheProviderDescriptor(name, validateSelected, factory));
        return services;
    }

    /// <summary>ثبت Memory و None پیش‌فرض و aliasهای واحد backend.</summary>
    public static IServiceCollection AddToobaCache(this IServiceCollection services)
    {
        services.AddToobaCacheProvider("Memory", _ => ValidateOptionsResult.Success,
            (sp, _) => ActivatorUtilities.CreateInstance<MemoryToobaCache>(sp));
        services.AddToobaCacheProvider("None", _ => ValidateOptionsResult.Success,
            (sp, _) => ActivatorUtilities.CreateInstance<DisabledToobaCache>(sp));
        services.AddSingleton<ICacheKeyBuilder, CanonicalCacheKeyBuilder>();
        services.AddSingleton<CacheInstrumentation>();
        services.AddSingleton<ICacheObserver>(sp => sp.GetRequiredService<CacheInstrumentation>());
        services.AddSingleton<ICacheProvider>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<CacheHostOptions>>().Value;
            var name = options.Enabled ? options.Provider.Trim() : "None";
            var descriptor = sp.GetServices<CacheProviderDescriptor>()
                .Single(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            return descriptor.Factory(sp, options);
        });
        services.AddSingleton<ICache>(sp => sp.GetRequiredService<ICacheProvider>());
        services.AddSingleton<ICacheInvalidator>(sp => sp.GetRequiredService<ICacheProvider>());
        services.AddSingleton<ICacheBatch>(sp => sp.GetRequiredService<ICacheProvider>() as ICacheBatch
            ?? ActivatorUtilities.CreateInstance<DisabledToobaCache>(sp));
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<CacheHostOptions>>().Value;
            var backend = sp.GetRequiredService<ICacheProvider>();
            return new CacheBatchSettings(options.Enabled && backend is ICacheBatch && backend is not DisabledToobaCache,
                options.StampedeProtection, options.MaxEntryBytes, TimeSpan.FromMinutes(options.BatchAbsoluteExpirationMinutes));
        });
        return services;
    }
}
