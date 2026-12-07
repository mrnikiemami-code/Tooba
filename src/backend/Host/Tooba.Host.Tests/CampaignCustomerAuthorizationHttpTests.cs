using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tooba.AccessControl.Infrastructure.Authorization;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Presentation.Errors;
using Xunit;

namespace Tooba.Host.Tests;

/// <summary>
/// S06: full production Host routing, middleware, error presentation and authorization adapters,
/// with a private TestServer and process-local authorization state. Never modifies DEV grants,
/// product configuration, the running Kestrel process, or the database. Explicit DEV opt-in.
/// </summary>
[Collection("PostgresSerial")]
public sealed class CampaignCustomerAuthorizationHttpTests
{
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Revoked_capability_and_unavailable_authority_fail_closed_through_host_http(bool marketplace)
    {
        Skip.If(Environment.GetEnvironmentVariable("TOOBA_S06_AUTH_OPT_IN") != "CONFIRMED_DEV",
            "Explicit existing DEV authorization HTTP opt-in required.");
        Assert.True(Environment.GetEnvironmentVariable("TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP") == "1",
            "Run test process with Development bootstrap disabled.");
        Assert.False(Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH") == "1",
            "The isolated TestServer must not attach the permanent DEV launcher.");
        var prefix = marketplace ? "TOOBA_S06_AUTH_MARKETPLACE" : "TOOBA_S06_AUTH_ALPHA";
        var database = marketplace ? "tooba_marketplace" : "tooba_alpha";
        var raw = Environment.GetEnvironmentVariable(prefix + "_CONNECTION");
        var actorRaw = Environment.GetEnvironmentVariable(prefix + "_ACTOR");
        Assert.True(!string.IsNullOrWhiteSpace(raw), "Existing DEV connection is required.");
        Assert.True(Guid.TryParse(actorRaw, out var actor) && actor != Guid.Empty,
            "Existing authorized DEV platform actor is required.");
        var connection = await VerifyReadOnlyTargetAsync(raw!, database);

        await using var factory = new IsolatedFactory(marketplace, connection);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
        });
        var authorization = factory.Services.GetRequiredService<TestAuthorizationSwitch>();
        Assert.Same(authorization, factory.Services.GetRequiredService<IAuthorizationService>());
        Assert.Same(authorization, factory.Services.GetRequiredService<IAuthorizationTupleWriter>());

        // A random absent campaign avoids all fixture writes. A typed promotion.missing
        // response proves that authentication and the whole authorization gate were passed.
        // The prior S06 live lifecycle separately establishes successful persisted 200 behavior.
        var path = $"/v1/admin/promotion-campaigns/{Guid.NewGuid():D}/customer-targeting/tree";
        var check = new AuthorizationCheck
        {
            Subject = AuthorizationSubject.ForUser(actor),
            Resource = new AuthorizationResource { Type = AuthorizationObjectTypes.Permission, Id = "promotion.view" },
            Permission = AuthorizationRelations.Check,
            CallContext = new AuthorizationCallContext
            {
                Edition = marketplace ? ToobaEdition.Marketplace : ToobaEdition.SingleStore,
                TenantId = marketplace ? null : "store-alpha",
            },
        };

        // Existing durable grants are recovered into this factory's own InMemory adapter.
        // Do not create an actor or grant a missing permission to make the test pass.
        Assert.True((await authorization.CanAsync(check, CancellationToken.None)).IsAllow,
            "Existing actor lacks projected promotion.view in this edition.");
        await ExpectAsync(client, actor, path, HttpStatusCode.NotFound, "promotion.missing");

        var revoke = new AuthorizationRelationshipWrite
        {
            Subject = check.Subject,
            Resource = check.Resource,
            Relation = AuthorizationRelations.Granted,
            Operation = AuthorizationRelationshipOperation.Delete,
        };
        await authorization.WriteAsync(revoke, CancellationToken.None);
        Assert.Equal(AuthorizationDecisionKind.Deny,
            (await authorization.CanAsync(check, CancellationToken.None)).Kind);
        try
        {
            // Same client/actor/request after actual deletion in the private real adapter.
            await ExpectAsync(client, actor, path, HttpStatusCode.Forbidden,
                FoundationErrorCodes.AdminAuthorizationDenied);
        }
        finally
        {
            // Restore only the relationship proven present above, in this private engine.
            // No persistent access-control assignment is touched.
            await authorization.WriteAsync(new AuthorizationRelationshipWrite
            {
                Subject = revoke.Subject,
                Resource = revoke.Resource,
                Relation = revoke.Relation,
                Operation = AuthorizationRelationshipOperation.Touch,
            }, CancellationToken.None);
        }
        await ExpectAsync(client, actor, path, HttpStatusCode.NotFound, "promotion.missing");

        // Inject unavailability only at the capability boundary, not at panel authentication,
        // by delegating to the existing production FailClosedAuthorizationAdapter.
        // No HTTP status or authorization decision is invented by the test wrapper.
        authorization.FaultEnabled = true;
        try
        {
            Assert.Equal(AuthorizationDecisionKind.Unavailable,
                (await authorization.CanAsync(check, CancellationToken.None)).Kind);
            await ExpectAsync(client, actor, path, HttpStatusCode.ServiceUnavailable,
                FoundationErrorCodes.AdminAuthorizationUnavailable);
        }
        finally
        {
            authorization.FaultEnabled = false;
        }
        await ExpectAsync(client, actor, path, HttpStatusCode.NotFound, "promotion.missing");
    }

    private static async Task ExpectAsync(HttpClient client, Guid actor, string path,
        HttpStatusCode expected, string errorCode)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = "alpha.localhost";
        request.Headers.Add("X-Tooba-Dev-Actor-User-Id", actor.ToString("D"));
        using var response = await client.SendAsync(request);
        Assert.Equal(expected, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(errorCode, body.RootElement.GetProperty("errorCode").GetString());
    }

    private static async Task<string> VerifyReadOnlyTargetAsync(string raw, string expectedDatabase)
    {
        var portRaw = Environment.GetEnvironmentVariable("TOOBA_S06_AUTH_PG_PORT");
        var systemId = Environment.GetEnvironmentVariable("TOOBA_S06_AUTH_PG_SYSTEM_ID");
        Assert.True(int.TryParse(portRaw, out var port) && port > 0 && port <= 65535,
            "Explicit existing DEV PostgreSQL port required.");
        Assert.True(!string.IsNullOrWhiteSpace(systemId) && systemId.All(char.IsAsciiDigit),
            "Explicit existing DEV PostgreSQL system identity required.");
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.True(cs.Database == expectedDatabase && cs.Port == port &&
            cs.Host is ("127.0.0.1" or "localhost" or "::1"),
            "Connection is not the approved local DEV target.");
        cs["Options"] = "-c default_transaction_read_only=on";
        await using var connection = new NpgsqlConnection(cs.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT current_database(), current_setting('transaction_read_only'), system_identifier::text FROM pg_control_system()",
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "DEV database identity query returned no row.");
        Assert.Equal(expectedDatabase, reader.GetString(0));
        Assert.Equal("on", reader.GetString(1));
        Assert.Equal(systemId, reader.GetString(2));
        return cs.ConnectionString;
    }

    private sealed class IsolatedFactory(bool marketplace, string readOnlyConnection) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // Marketplace's existing DEV actor seam intentionally requires Development.
            // The test process must have TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP=1 before startup.
            builder.UseEnvironment(Environments.Development);
            builder.ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Tooba:Edition"] = marketplace ? "Marketplace" : "SingleStore",
                    ["Tooba:DeploymentId"] = "s06-private-authorization-test",
                    ["Tooba:Marketplace:ConnectionReference"] = "marketplace",
                    ["Tooba:SingleStore:Tenants:0:TenantId"] = "store-alpha",
                    ["Tooba:SingleStore:Tenants:0:Status"] = "Active",
                    ["Tooba:SingleStore:Tenants:0:ConnectionReference"] = "tenant-alpha",
                    ["Tooba:SingleStore:Tenants:0:Hosts:0"] = "alpha.localhost",
                    ["Tooba:PostgreSQL:ConnectionReferences:" + (marketplace ? "marketplace" : "tenant-alpha")] = readOnlyConnection,
                    ["Tooba:Authorization:Mode"] = "InMemory",
                    ["Tooba:Authorization:ApplySchemaOnStartup"] = "false",
                    ["Tooba:Outbox:Enabled"] = "false",
                    ["Tooba:Messaging:Enabled"] = "false",
                    ["Tooba:CartExpiry:Enabled"] = "false",
                    ["Tooba:PaymentReconciliation:Enabled"] = "false",
                    ["Payment:Mode"] = "Sandbox",
                }));
            builder.ConfigureTestServices(services =>
            {
                // A test-only private service provider. Keep the framework web-host service,
                // but do not start business workers, background dispatch or schema bootstraps.
                foreach (var registration in services.Where(d => d.ServiceType == typeof(IHostedService)
                    && d.ImplementationType?.FullName != "Microsoft.AspNetCore.Hosting.GenericWebHostService").ToArray())
                    services.Remove(registration);
                services.RemoveAll<IAuthorizationService>();
                services.RemoveAll<IAuthorizationTupleWriter>();
                services.AddSingleton(sp => new TestAuthorizationSwitch(
                    sp.GetRequiredService<InMemoryAuthorizationAdapter>(),
                    sp.GetRequiredService<FailClosedAuthorizationAdapter>()));
                services.AddSingleton<IAuthorizationService>(sp => sp.GetRequiredService<TestAuthorizationSwitch>());
                services.AddSingleton<IAuthorizationTupleWriter>(sp => sp.GetRequiredService<TestAuthorizationSwitch>());
            });
        }
    }

    private sealed class TestAuthorizationSwitch(
        InMemoryAuthorizationAdapter healthy,
        FailClosedAuthorizationAdapter unavailable) : IAuthorizationService, IAuthorizationTupleWriter
    {
        public volatile bool FaultEnabled;

        public Task<AuthorizationDecision> CanAsync(AuthorizationCheck check, CancellationToken cancellationToken) =>
            FaultEnabled && check.Resource.Type == AuthorizationObjectTypes.Permission &&
            check.Resource.Id == "promotion.view"
                ? unavailable.CanAsync(check, cancellationToken)
                : healthy.CanAsync(check, cancellationToken);

        public Task WriteAsync(AuthorizationRelationshipWrite write, CancellationToken cancellationToken) =>
            healthy.WriteAsync(write, cancellationToken);
    }
}
