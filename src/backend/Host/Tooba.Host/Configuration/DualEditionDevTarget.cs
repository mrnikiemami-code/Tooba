using Npgsql;
using Tooba.BuildingBlocks;
using System.Text.RegularExpressions;

namespace Tooba.Host.Configuration;

/// <summary>Opt-in, local-only DEV process/DB identity gate for the two permanent development profiles.</summary>
internal static class DualEditionDevTarget
{
    internal static bool Enabled => Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH") == "1";

    internal static void AssertDevelopment(string? environment)
    {
        if (!string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Dual-edition switch is Development only.");
    }

    internal static string ExpectedDatabase(ToobaEdition edition, string reference, string? tenantId)
        => (edition, reference, tenantId) switch
        {
            (ToobaEdition.SingleStore, "tenant-alpha", "store-alpha") => "tooba_alpha",
            (ToobaEdition.Marketplace, "marketplace", null) => "tooba_marketplace",
            _ => throw new InvalidOperationException("Unrecognized dual-edition development target."),
        };

    internal static async Task VerifyDatabaseAsync(string connectionString, ToobaEdition edition, string reference, string? tenantId)
        => await VerifyPhysicalAsync(connectionString, ExpectedDatabase(edition, reference, tenantId));

    private static async Task VerifyPhysicalAsync(string connectionString, string expected)
    {
        var systemId = Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_PG_SYSTEM_ID");
        if (string.IsNullOrWhiteSpace(systemId) || !Regex.IsMatch(systemId, @"^\d+$"))
            throw new InvalidOperationException("Verified local PostgreSQL system identity required.");
        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            if (builder.Database != expected || builder.Host is not ("127.0.0.1" or "localhost" or "::1"))
                throw new InvalidOperationException("Dual-edition database name or local endpoint mismatch.");
            await using var connection = new NpgsqlConnection(builder.ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT current_database(), system_identifier::text FROM pg_control_system()", connection);
            await using var reader = await command.ExecuteReaderAsync();
            if (!await reader.ReadAsync() || reader.GetString(0) != expected || reader.GetString(1) != systemId)
                throw new InvalidOperationException("Dual-edition actual PostgreSQL identity mismatch.");
        }
        catch (NpgsqlException)
        {
            throw new InvalidOperationException("Could not verify dual-edition database identity; no migration or startup allowed.");
        }
    }

    internal static async Task<IDisposable?> AttachHostAsync(WebApplication app)
    {
        if (!Enabled) return null;
        AssertDevelopment(app.Environment.EnvironmentName);
        var registry = app.Services.GetRequiredService<ControlPlaneRegistry>();
        var resolver = app.Services.GetRequiredService<IDatabaseConnectionResolver>();
        var marketplace = registry.Edition == ToobaEdition.Marketplace;
        var reference = marketplace ? registry.MarketplaceConnectionReference?.Value
            : registry.Tenants.TryGetValue("store-alpha", out var tenant) && tenant.Status == TenantStatus.Active && registry.Tenants.Values.Count(t => t.Status == TenantStatus.Active) == 1
                ? tenant.ConnectionReference.Value : null;
        var expectedDeployment = marketplace ? "dev-marketplace" : "dev-singlestore";
        if (reference is null || registry.DeploymentId != expectedDeployment)
            throw new InvalidOperationException("Dual-edition deployment identity mismatch.");
        await VerifyDatabaseAsync(resolver.Resolve(new ConnectionReference(reference)), registry.Edition, reference, marketplace ? null : "store-alpha");
        var messaging = app.Configuration["Tooba:Messaging:ConnectionReference"];
        if (app.Configuration.GetValue<bool>("Tooba:Messaging:Enabled"))
        {
            if (marketplace && messaging != "marketplace" || !marketplace && messaging != "messaging")
                throw new InvalidOperationException("Dual-edition transport isolation mismatch.");
            var transport = resolver.Resolve(new ConnectionReference(messaging!));
            var transportDb = new NpgsqlConnectionStringBuilder(transport).Database;
            if (marketplace ? transportDb != "tooba_marketplace" : transportDb is not ("tooba_messaging" or "tooba_alpha"))
                throw new InvalidOperationException("Dual-edition transport database mismatch.");
            await VerifyPhysicalAsync(transport, transportDb!);
        }
        if (app.Configuration["Tooba:Authorization:Mode"] != "InMemory" || app.Configuration["Payment:Mode"] != "Sandbox")
            throw new InvalidOperationException("Dual-edition requires local InMemory authorization and sandbox payment.");
        if (Environment.GetEnvironmentVariable("TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP") == "1")
            throw new InvalidOperationException("Dual-edition requires its normal scoped Development bootstrap.");
        var name = Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_STOP_EVENT");
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(name) || !Regex.IsMatch(name, @"^Global\\ToobaDevSwitch-[0-9a-f]{32}$"))
            throw new InvalidOperationException("Verified Windows launcher stop event required.");
        return new StopLease(name, app.Lifetime);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private sealed class StopLease : IDisposable
    {
        private readonly EventWaitHandle _signal;
        private readonly RegisteredWaitHandle _wait;
        internal StopLease(string name, IHostApplicationLifetime lifetime)
        {
            _signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var created);
            if (!created) { _signal.Dispose(); throw new InvalidOperationException("Switch event already exists."); }
            _wait = ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) => lifetime.StopApplication(), null, Timeout.Infinite, executeOnlyOnce: true);
        }
        public void Dispose()
        {
            _wait.Unregister(null);
            _signal.Dispose();
        }
    }
}
