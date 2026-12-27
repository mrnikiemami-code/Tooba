using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Host.Configuration;

namespace Tooba.Host.Persistence;

/// <summary>
/// پیاده‌سازی Host برای تبدیل <see cref="ConnectionReference"/> به رشتهٔ Npgsql از پیکربندی.
/// رشتهٔ اتصال پارس می‌شود اما هرگز لاگ یا به کلاینت برنمی‌گردد.
/// </summary>
internal sealed class DatabaseConnectionResolver : IDatabaseConnectionResolver
{
    private readonly ToobaPlatformOptions _options;

    /// <summary>
    /// resolver را به options فرآیند وصل می‌کند.
    /// </summary>
    public DatabaseConnectionResolver(Microsoft.Extensions.Options.IOptions<ToobaPlatformOptions> options)
    {
        _options = options.Value;
    }

    internal static void EnsureDistinctTargets(ToobaPlatformOptions options, IEnumerable<TenantRecord> tenants)
    {
        var references = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new HashSet<(string Host, int Port, string Database)>();
        foreach (var tenant in tenants)
        {
            var reference = tenant.ConnectionReference.Value;
            if (!references.Add(reference.Trim()))
                throw new InvalidOperationException("SingleStore tenants must use distinct connection references.");

            if (!options.PostgreSQL.ConnectionReferences.TryGetValue(reference, out var value)
                || string.IsNullOrWhiteSpace(value))
                continue; // Existing production and request checks handle missing configuration.

            NpgsqlConnectionStringBuilder settings;
            try
            {
                settings = new NpgsqlConnectionStringBuilder(value);
            }
            catch (ArgumentException)
            {
                throw new InvalidOperationException("Invalid SingleStore database configuration.");
            }

            var database = settings.Database;
            var hosts = settings.Host;
            if (string.IsNullOrWhiteSpace(database) || string.IsNullOrWhiteSpace(hosts))
                throw new InvalidOperationException("SingleStore requires an explicit database and host.");

            var endpoints = hosts.Split(',', StringSplitOptions.TrimEntries)
                .Select(host => host.StartsWith('/') ? host : host.TrimEnd('.').ToLowerInvariant())
                .Distinct(StringComparer.Ordinal);
            foreach (var endpoint in endpoints)
            {
                if (endpoint.Length == 0 || !targets.Add((endpoint, settings.Port, database)))
                    throw new InvalidOperationException("SingleStore tenants must use separate databases.");
            }
        }
    }

    /// <inheritdoc />
    public string Resolve(ConnectionReference reference)
    {
        if (string.IsNullOrWhiteSpace(reference.Value)
            || !_options.PostgreSQL.ConnectionReferences.TryGetValue(reference.Value, out var connectionString)
            || string.IsNullOrWhiteSpace(connectionString))
        {
            throw new PlatformHttpException(
                StatusCodes.Status503ServiceUnavailable,
                "Service Unavailable",
                "platform.connection.unconfigured");
        }

        try
        {
            _ = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException)
        {
            throw new PlatformHttpException(
                StatusCodes.Status503ServiceUnavailable,
                "Service Unavailable",
                "platform.connection.unconfigured");
        }

        return connectionString;
    }
}
