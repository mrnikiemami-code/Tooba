using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Directories;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.Localization.Infrastructure.Persistence;
using Tooba.Persistence;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Xunit;
using Xunit.Abstractions;

namespace Tooba.Host.Tests;

/// <summary>
/// B07: the real eligibility as assembled by Host DI — the campaign-owned persisted tree read by the
/// real Promotion directory and the real CustomerAudience owner probe over persisted membership rows.
/// One hosted composition per edition; no population enumeration, no schema-1 economic execution.
/// </summary>
[Collection("PostgresSerial")]
public sealed class CampaignCustomerEligibilityPostgresTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Typed_eligibility_uses_the_real_tree_and_owner_membership_in_both_editions(bool marketplace)
    {
        Skip.If(Environment.GetEnvironmentVariable("TOOBA_S08_HTTP_OPT_IN") != "CONFIRMED_DEV",
            "Requires explicit existing DEV fixture opt-in.");
        Assert.Equal("1", Environment.GetEnvironmentVariable("TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP"));
        Assert.NotEqual("1", Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH"));
        var dbName = marketplace ? "tooba_marketplace" : "tooba_alpha";
        var connection = await VerifyTargetAsync(dbName);
        var market = Env("TOOBA_S08_HTTP_MARKET");
        Assert.True(market.Length <= 16 && market == market.Trim());
        var otherMarket = market == "IR" ? "TR" : "IR";
        var tenant = marketplace ? null : "store-alpha";
        var seller = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var tag = "S08B-E" + Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;

        var typedCampaign = Guid.NewGuid();
        var untypedCampaign = Guid.NewGuid();
        var typedRule = Guid.NewGuid();
        var untypedRule = Guid.NewGuid();
        var includeRoot = Guid.NewGuid();
        var excludeRoot = Guid.NewGuid();
        var directCriterion = Guid.NewGuid();
        var level = Guid.NewGuid();
        var group = Guid.NewGuid();
        var includeSet = Guid.NewGuid();
        var buyer = Guid.NewGuid();
        var excludedBuyer = Guid.NewGuid();
        var bystander = Guid.NewGuid();
        var foreignPartyId = Guid.NewGuid();

        await using var factory = new EligibilityFactory(marketplace, connection);
        var journal = Path.Combine(Path.GetTempPath(), "tooba-s08b-eligibility-" + dbName + ".json");
        Assert.False(File.Exists(journal), "Prior fixture journal exists; recover only these exact IDs first.");
        var publish = new
        {
            dbName, market, seller, actor,
            typedCampaign, untypedCampaign, typedRule, untypedRule, includeSet,
            trees = new[] { typedCampaign },
            masters = new[] { level, group },
            customers = new[] { buyer, excludedBuyer, bystander }
        };
        await using (var file = new FileStream(journal, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        {
            await JsonSerializer.SerializeAsync(file, publish);
            await file.FlushAsync();
            file.Flush(true);
        }
        try
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var provider = scope.ServiceProvider;
            // The same trusted context a Host evaluation scope receives.
            provider.GetRequiredService<ICommerceContextAssigner>().Assign(marketplace
                ? new CommerceContext(new EditionContext(ToobaEdition.Marketplace, "s08b-eligibility"), null,
                    new ConnectionReference("marketplace"), "s08b-eligibility")
                : OutboxTestContextFactory.SingleStore("store-alpha", "tenant-alpha", "s08b-eligibility"));
            provider.GetRequiredService<IStoreCommerceContextAssigner>().Assign(
                new StoreCommerceContext(market, "IRR", "Marketplace") { AllowedMarkets = [market] });

            Guid defaultLanguage;
            await using (var locale = Db<LocalizationDbContext>(connection, LocalizationDbContext.Schema, x => new(x)))
                defaultLanguage = await locale.Languages.Where(x => x.IsActive && x.IsDefault).Select(x => x.LanguageId).SingleAsync();

            var audienceScope = marketplace ? new AudienceScope(null, market, seller) : new AudienceScope(tenant, market, null);
            var audience = provider.GetRequiredService<CustomerAudienceDbContext>();
            var levelMaster = AudienceMaster.Create(level, audienceScope, AudienceReferenceKind.MembershipLevel,
                tag + "L", [new(defaultLanguage, tag + " level")], now);
            var groupMaster = AudienceMaster.Create(group, audienceScope, AudienceReferenceKind.CustomerGroup,
                tag + "G", [new(defaultLanguage, tag + " group")], now);
            audience.Masters.AddRange(levelMaster, groupMaster);
            // Persisted membership: buyer/bystander hold the level; excludedBuyer additionally holds the group.
            // One customer state per buyer; both kinds hang off the same state row.
            var states = new Dictionary<Guid, AudienceCustomerState>();
            foreach (var member in new[] { buyer, bystander, excludedBuyer })
            {
                var state = AudienceCustomerState.Create(audienceScope, member);
                state.Advance(0);
                states[member] = state;
                audience.Add(state);
                audience.Add(AudienceAssignmentPeriod.Start(Guid.NewGuid(), state, levelMaster, actor, now));
            }
            audience.Add(AudienceAssignmentPeriod.Start(Guid.NewGuid(), states[excludedBuyer], groupMaster, actor, now));
            await audience.SaveChangesAsync();

            var promotion = provider.GetRequiredService<PromotionDbContext>();
            var typed = CommercialCampaign.CreateDraft(typedCampaign, seller, tag + "-T", now.AddDays(-2), null, now, market);
            var typedDefinition = typed.CreateRuleDraft(typedRule, tag + "-TR", now.AddDays(-2));
            var untyped = CommercialCampaign.CreateDraft(untypedCampaign, seller, tag + "-U", now.AddDays(-2), null, now, market);
            var untypedDefinition = untyped.CreateRuleDraft(untypedRule, tag + "-UR", now.AddDays(-2));
            // Direct customers live only in the committed selection set, never in the tree.
            var set = CampaignCustomerSelectionSet.Create(includeSet, typed, "include", directCriterion, now);
            set.ApplyCommittedDelta(1, added: 2, removed: 0);
            static CampaignCustomerTreeDefinition Definition(
                IEnumerable<(Guid Id, Guid? Parent, string Side, int Order, string Kind, string Op)> nodes) =>
                new("selected", nodes.Select(n => new CampaignCustomerTreeNode(n.Id, n.Parent, n.Side, n.Order, n.Kind, n.Op)).ToArray());
            var originalDefinition = Definition([
                (includeRoot, null, "include", 0, "group", "all"),
                (excludeRoot, null, "exclude", 0, "group", "any"),
                (directCriterion, includeRoot, "include", 0, "direct_customer", "in"),
                (level, includeRoot, "include", 1, "membership_level", "in"),
                (group, excludeRoot, "exclude", 0, "customer_group", "in")]);
            var authored = CampaignCustomerTargetTree.Create(typedCampaign, originalDefinition);
            promotion.Add(typed); promotion.Add(typedDefinition); promotion.Add(untyped); promotion.Add(untypedDefinition);
            promotion.Add(set);
            promotion.Add(CampaignCustomerSelectionMember.Create(set, buyer));
            promotion.Add(CampaignCustomerSelectionMember.Create(set, excludedBuyer));
            promotion.Add(authored);
            await promotion.SaveChangesAsync();

            var eligibilityFactory = provider.GetRequiredService<ICampaignCustomerEligibilityFactory>();
            PromotionEligibilityFacts Facts(Guid customerParty = default) => new(Guid.NewGuid(), Guid.NewGuid(), null,
                seller, market, "Marketplace", "IRR", customerParty == default ? foreignPartyId : customerParty,
                null, 1m, 1_000_000m, null);

            // Schema-0 regression: an untyped campaign with no authored tree keeps eligibility unchanged (null policy).
            Assert.Null(await eligibilityFactory.CreateAsync([untypedDefinition], market, seller, CancellationToken.None));

            var policy = await eligibilityFactory.CreateAsync([typedDefinition], market, seller, CancellationToken.None);
            Assert.NotNull(policy);
            Assert.Equal(typedCampaign, policy!.CampaignFor(typedRule));

            var control = factory.Control;
            var before = control.Probes;
            // Eligible: the level is held, the direct set contains the trusted CustomerUserId, no exclusion applies.
            Assert.True(await policy.MatchesCustomerAsync(typedCampaign, buyer, Facts(), CancellationToken.None));
            // One buyer, one probe per typed leaf: the level and the group. No population is enumerated.
            Assert.Equal(2, control.Probes - before);
            Assert.Equal(new[] { level, group }.OrderBy(x => x), control.ProbedReferences.Distinct().OrderBy(x => x));
            Assert.All(control.ProbedBuyers.Distinct(), id => Assert.Equal(buyer, id));
            // Exclusion has priority over an otherwise satisfied include side.
            Assert.False(await policy.MatchesCustomerAsync(typedCampaign, excludedBuyer, Facts(), CancellationToken.None));
            // The include root is "all": the level alone is not sufficient without the direct membership.
            Assert.False(await policy.MatchesCustomerAsync(typedCampaign, bystander, Facts(), CancellationToken.None));
            // A Party ID substituted for the trusted CustomerUserId cannot prove membership.
            Assert.False(await policy.MatchesCustomerAsync(typedCampaign, foreignPartyId, Facts(), CancellationToken.None));

            // The economic Party-ID path stays gated for typed campaigns (schema-1 activation is out of scope).
            var gated = await Assert.ThrowsAsync<ContractOperationException>(() =>
                policy.MatchesAsync(typedCampaign, Facts(buyer), CancellationToken.None));
            Assert.Equal(PromotionErrorCodes.CampaignValidation, gated.Code);

            // The real owner outage fails closed as a typed fault, never as a silent match.
            control.Fault = true;
            try
            {
                var outage = await Assert.ThrowsAsync<ContractOperationException>(() =>
                    policy.MatchesCustomerAsync(typedCampaign, buyer, Facts(), CancellationToken.None));
                Assert.Equal(PromotionErrorCodes.CampaignValidation, outage.Code);
            }
            finally { control.Fault = false; }

            // Wrong trusted market or seller cannot re-scope the persisted campaign.
            await Assert.ThrowsAsync<ContractOperationException>(() =>
                eligibilityFactory.CreateAsync([typedDefinition], otherMarket, seller, CancellationToken.None));
            await Assert.ThrowsAsync<ContractOperationException>(() =>
                eligibilityFactory.CreateAsync([typedDefinition], market, Guid.NewGuid(), CancellationToken.None));

            // A negative exclusion leaf over an unknown reference must not widen eligibility.
            var unknownNegative = Guid.NewGuid();
            authored.Replace(Definition([
                (includeRoot, null, "include", 0, "group", "all"),
                (excludeRoot, null, "exclude", 0, "group", "any"),
                (directCriterion, includeRoot, "include", 0, "direct_customer", "in"),
                (level, includeRoot, "include", 1, "membership_level", "in"),
                (unknownNegative, excludeRoot, "exclude", 0, "customer_group", "not_in")]));
            await promotion.SaveChangesAsync();
            var negativePolicy = await eligibilityFactory.CreateAsync([typedDefinition], market, seller, CancellationToken.None);
            Assert.False(await negativePolicy!.MatchesCustomerAsync(typedCampaign, buyer, Facts(), CancellationToken.None));

            // Restore the authored tree: a retired include reference stops admitting anyone.
            authored.Replace(originalDefinition);
            await promotion.SaveChangesAsync();
            var master = await audience.Masters.SingleAsync(x => x.Id == level);
            master.Retire(1, DateTimeOffset.UtcNow);
            await audience.SaveChangesAsync();
            var retiredPolicy = await eligibilityFactory.CreateAsync([typedDefinition], market, seller, CancellationToken.None);
            Assert.False(await retiredPolicy!.MatchesCustomerAsync(typedCampaign, buyer, Facts(), CancellationToken.None));
            output.WriteLine("Real owner probe, exclusion priority, negative/retired fail-closed, wrong scope and outage verified.");
        }
        finally
        {
            var errors = new List<Exception>();
            async Task Clean(Func<Task> work) { try { await work(); } catch (Exception ex) { errors.Add(ex); } }
            await Clean(async () =>
            {
                await using var db = Db<PromotionDbContext>(connection, PromotionDbContext.Schema, x => new(x));
                await using var tx = await db.Database.BeginTransactionAsync();
                Guid[] campaigns = [typedCampaign, untypedCampaign], rules = [typedRule, untypedRule];
                await db.Set<CampaignCustomerSelectionMember>().Where(x => x.SelectionSetId == includeSet).ExecuteDeleteAsync();
                await db.Set<CampaignCustomerSelectionSet>().Where(x => campaigns.Contains(x.CampaignId)).ExecuteDeleteAsync();
                await db.Set<CampaignCustomerTargetTree>().Where(x => campaigns.Contains(x.CampaignId)).ExecuteDeleteAsync();
                await db.Promotions.Where(x => rules.Contains(x.PromotionId)).ExecuteDeleteAsync();
                await db.Set<CommercialCampaign>().Where(x => campaigns.Contains(x.CampaignId)).ExecuteDeleteAsync();
                await tx.CommitAsync();
                Assert.False(await db.Set<CommercialCampaign>().AnyAsync(x => campaigns.Contains(x.CampaignId)));
            });
            await Clean(async () =>
            {
                await using var db = Db<CustomerAudienceDbContext>(connection, CustomerAudienceDbContext.Schema, x => new(x));
                await using var tx = await db.Database.BeginTransactionAsync();
                Guid[] masters = [level, group], customers = [buyer, excludedBuyer, bystander];
                await db.Set<AudienceAssignmentPeriod>().Where(x => masters.Contains(x.ReferenceId)).ExecuteDeleteAsync();
                await db.Set<AudienceCustomerState>().Where(x => customers.Contains(x.CustomerUserId)).ExecuteDeleteAsync();
                await db.Set<AudienceMasterLabel>().Where(x => masters.Contains(x.MasterId)).ExecuteDeleteAsync();
                await db.Masters.Where(x => masters.Contains(x.Id)).ExecuteDeleteAsync();
                await tx.CommitAsync();
                Assert.False(await db.Masters.AnyAsync(x => masters.Contains(x.Id)));
                Assert.False(await db.Set<AudienceAssignmentPeriod>().AnyAsync(x => masters.Contains(x.ReferenceId)));
            });
            if (errors.Count != 0) throw new AggregateException("Fixture cleanup incomplete; journal retained.", errors);
            File.Delete(journal);
            output.WriteLine("Independent eligibility fixture cleanup verified.");
        }
    }

    private static T Db<T>(string connection, string schema, Func<DbContextOptions<T>, T> create) where T : DbContext
    {
        var builder = new DbContextOptionsBuilder<T>();
        ToobaNpgsql.ConfigureModuleContext(builder, connection, schema, typeof(T));
        return create(builder.Options);
    }

    private static string Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value :
        throw new InvalidOperationException("Missing explicit DEV setting: " + name);

    private static async Task<string> VerifyTargetAsync(string database)
    {
        var prefix = database == "tooba_alpha" ? "TOOBA_S06_AUTH_ALPHA" : "TOOBA_S06_AUTH_MARKETPLACE";
        var cs = new NpgsqlConnectionStringBuilder(Env(prefix + "_CONNECTION"));
        Assert.Equal(database, cs.Database);
        Assert.Equal(int.Parse(Env("TOOBA_S06_AUTH_PG_PORT")), cs.Port);
        Assert.True(cs.Host is "127.0.0.1" or "localhost" or "::1");
        cs.Pooling = false; cs.ApplicationName = "tooba-s08b-eligibility-fixture";
        await using var connection = new NpgsqlConnection(cs.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT current_database(), current_setting('transaction_read_only'), system_identifier::text FROM pg_control_system()", connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(database, reader.GetString(0)); Assert.Equal("off", reader.GetString(1));
        Assert.Equal(Env("TOOBA_S06_AUTH_PG_SYSTEM_ID"), reader.GetString(2));
        return cs.ConnectionString;
    }

    /// <summary>Test-only observer over the real owner probe; state is shared across scopes via the host.</summary>
    public sealed class EligibilityControl
    {
        public volatile bool Fault;
        public int Probes;
        public List<Guid> ProbedReferences { get; } = [];
        public List<Guid> ProbedBuyers { get; } = [];
    }

    private sealed class EligibilityProbe(AudienceMembershipDirectory inner, EligibilityControl control)
        : ICustomerAudienceMembershipEligibility
    {
        public async Task<bool> IsMemberAsync(AudienceScope scope, AudienceReferenceKind kind, Guid referenceId,
            Guid customerUserId, CancellationToken token) =>
            await ProbeAsync(scope, kind, referenceId, customerUserId, token) == true;

        public Task<bool?> ProbeAsync(AudienceScope scope, AudienceReferenceKind kind, Guid referenceId,
            Guid customerUserId, CancellationToken token)
        {
            Interlocked.Increment(ref control.Probes);
            lock (control) { control.ProbedReferences.Add(referenceId); control.ProbedBuyers.Add(customerUserId); }
            if (control.Fault) throw new ContractOperationException(CustomerAudienceErrorCodes.Unavailable);
            return inner.ProbeAsync(scope, kind, referenceId, customerUserId, token);
        }
    }

    private sealed class EligibilityFactory(bool marketplace, string connection) : WebApplicationFactory<Program>
    {
        public EligibilityControl Control { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(Environments.Development);
            builder.ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Tooba:Edition"] = marketplace ? "Marketplace" : "SingleStore",
                ["Tooba:DeploymentId"] = "s08b-eligibility",
                ["Tooba:Marketplace:ConnectionReference"] = "marketplace",
                ["Tooba:SingleStore:Tenants:0:TenantId"] = "store-alpha",
                ["Tooba:SingleStore:Tenants:0:Status"] = "Active",
                ["Tooba:SingleStore:Tenants:0:ConnectionReference"] = "tenant-alpha",
                ["Tooba:SingleStore:Tenants:0:Hosts:0"] = "alpha.localhost",
                ["Tooba:PostgreSQL:ConnectionReferences:" + (marketplace ? "marketplace" : "tenant-alpha")] = connection,
                ["Tooba:StoreCommerce:Market"] = Env("TOOBA_S08_HTTP_MARKET"),
                ["Tooba:StoreCommerce:AllowedMarkets:0"] = Env("TOOBA_S08_HTTP_MARKET"),
                ["Tooba:StoreCommerce:DefaultCurrency"] = "IRR",
                ["Tooba:StoreCommerce:SalesChannel"] = "Marketplace",
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:Market"] = Env("TOOBA_S08_HTTP_MARKET"),
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:AllowedMarkets:0"] = Env("TOOBA_S08_HTTP_MARKET"),
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:DefaultCurrency"] = "IRR",
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:SalesChannel"] = "Marketplace",
                ["Tooba:Authorization:Mode"] = "InMemory",
                ["Tooba:Authorization:ApplySchemaOnStartup"] = "false",
                ["Tooba:Outbox:Enabled"] = "false", ["Tooba:Messaging:Enabled"] = "false",
                ["Tooba:CartExpiry:Enabled"] = "false", ["Tooba:PaymentReconciliation:Enabled"] = "false",
                ["CustomerAudience:Bulk:Maintenance:Enabled"] = "false", ["Payment:Mode"] = "Sandbox"
            }));
            builder.ConfigureTestServices(services =>
            {
                foreach (var registration in services.Where(d => d.ServiceType == typeof(IHostedService)
                    && d.ImplementationType?.FullName != "Microsoft.AspNetCore.Hosting.GenericWebHostService").ToArray())
                    services.Remove(registration);
                services.RemoveAll<ICustomerAudienceMembershipEligibility>();
                services.AddScoped<ICustomerAudienceMembershipEligibility>(sp => new EligibilityProbe(
                    new AudienceMembershipDirectory(sp.GetRequiredService<CustomerAudienceDbContext>(),
                        sp.GetRequiredService<AudienceScopeGuard>()), Control));
            });
        }
    }
}
