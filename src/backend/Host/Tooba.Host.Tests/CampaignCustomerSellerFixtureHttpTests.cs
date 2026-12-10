using System.Net;
using System.Net.Http.Json;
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
using Tooba.AccessControl.Application.Permissions;
using Tooba.AccessControl.Contracts.Enums;
using Tooba.AccessControl.Domain.Aggregates;
using Tooba.AccessControl.Infrastructure.Authorization;
using Tooba.AccessControl.Infrastructure.Persistence;
using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.Localization.Infrastructure.Persistence;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Persistence;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace Tooba.Host.Tests;

/// <summary>
/// Owner-approved, explicitly opted-in shared Marketplace DEV fixture. Real Host TestServer,
/// role/ceiling/assignment and Order/Promotion PostgreSQL records; private real authorization
/// membership tuples. No login accounts or Party master data created: the existing Development
/// actor-header seam is intentional. Not a live seller-account commissioning or production test.
/// </summary>
[Collection("PostgresSerial")]
public sealed class CampaignCustomerSellerFixtureHttpTests(ITestOutputHelper output)
{
    private static readonly string[] Permissions = ["promotion.view", "promotion.manage", "order.view"];
    private static readonly object Query = new
    {
        page = 1, pageSize = 20, search = (string?)null,
        sort = Array.Empty<object>(), filters = Array.Empty<object>()
    };

    [SkippableFact]
    public async Task Marketplace_seller_membership_and_owner_isolation_through_real_http()
    {
        Skip.If(Environment.GetEnvironmentVariable("TOOBA_S06_SELLER_OPT_IN") !=
            "CONFIRMED_SHARED_DEV_FIXTURE", "Requires explicit shared DEV fixture approval.");
        Assert.Equal("1", Environment.GetEnvironmentVariable("TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP"));
        Assert.NotEqual("1", Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH"));
        Assert.Equal("CONFIRMED_SINGLESTORE_ONLY", Env("TOOBA_S06_SELLER_RUNTIME_GUARD"));
        var connection = await VerifyTargetAsync();
        var market = Env("TOOBA_S06_SELLER_MARKET");
        Assert.True(market.Length <= 16 && market == market.Trim());
        var otherMarket = market == "IR" ? "TR" : "IR";
        var admin = Guid.Parse(Env("TOOBA_S06_AUTH_MARKETPLACE_ACTOR"));
        Assert.NotEqual(Guid.Empty, admin);
        var journal = Path.GetFullPath(Env("TOOBA_S06_SELLER_FIXTURE_JOURNAL"));
        Assert.False(File.Exists(journal), "Prior fixture journal exists; reconcile it before any new writes.");
        Assert.All(Permissions, permission => Assert.True(PermissionCatalog.IsDelegable(permission)));
        var a = OwnerFixture.Create();
        var b = OwnerFixture.Create();
        var deniedActor = Guid.NewGuid();
        var excludedCustomer = Guid.NewGuid();
        var excludedCheckout = Guid.NewGuid();
        var excludedOrder = Guid.NewGuid();

        await using var factory = new FixtureHost(connection);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false, HandleCookies = false
        });
        client.Timeout = TimeSpan.FromSeconds(60);
        var engine = factory.Services.GetRequiredService<InMemoryAuthorizationAdapter>();
        Assert.Same(engine, factory.Services.GetRequiredService<IAuthorizationService>());
        Assert.Same(engine, factory.Services.GetRequiredService<IAuthorizationTupleWriter>());

        // Prove real existing platform authority in the private Host before fixture writes.
        await Send(client, admin, null, HttpMethod.Get,
            "/v1/admin/promotion-campaigns/" + Guid.NewGuid() + "/customer-targeting/tree",
            null, HttpStatusCode.NotFound, "promotion.missing", "admin-preflight");

        await AssertNoFixtureRowsAsync(connection, a, b, deniedActor, excludedCustomer,
            excludedCheckout, excludedOrder, [], []);
        // Exclusive creation: retain on unsuccessful cleanup for targeted recovery after process failure.
        var manifest = JsonSerializer.Serialize(new
        {
            database = "tooba_marketplace", systemId = Env("TOOBA_S06_AUTH_PG_SYSTEM_ID"),
            market, otherMarket, a, b, deniedActor, excludedCustomer, excludedCheckout, excludedOrder
        });
        await using (var stream = new FileStream(journal, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        {
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(manifest);
            await writer.FlushAsync();
            stream.Flush(flushToDisk: true);
        }
        output.WriteLine("Fixture recovery journal created before writes; unique fixture scope: " + a.Campaign);
        try
        {
            await SeedAsync(connection, a, b, market, otherMarket, excludedCustomer, excludedCheckout, excludedOrder);
            // Real member relationships in the private adapter; no persistent membership changes.
            await MemberAsync(engine, a.Actor, a.Seller);
            await MemberAsync(engine, b.Actor, b.Seller);
            await MemberAsync(engine, deniedActor, a.Seller);

            var pathA = SellerPath(a.Campaign);
            var pathB = SellerPath(b.Campaign);
            await Send(client, a.Actor, a.Seller, HttpMethod.Get, pathA + "/tree", null,
                HttpStatusCode.OK, null, "seller-A-own-200");
            await Send(client, b.Actor, b.Seller, HttpMethod.Get, pathB + "/tree", null,
                HttpStatusCode.OK, null, "seller-B-own-200");
            await Send(client, deniedActor, a.Seller, HttpMethod.Get, pathA + "/tree", null,
                HttpStatusCode.Forbidden, "seller.authorization.denied", "member-without-grants-403");
            await Send(client, a.Actor, b.Seller, HttpMethod.Get, pathB + "/tree", null,
                HttpStatusCode.Forbidden, "seller.authorization.denied", "seller-header-spoof-403");
            await Send(client, b.Actor, b.Seller, HttpMethod.Get, pathA + "/tree", null,
                HttpStatusCode.NotFound, "promotion.missing", "foreign-owner-tree-404");

            var sessionA = await StartAsync(client, a);
            var sessionB = await StartAsync(client, b);
            var sessionPathA = pathA + "/edit-sessions/" + sessionA;
            var sessionPathB = pathB + "/edit-sessions/" + sessionB;
            await AssertPageAsync(client, a.Actor, a.Seller, sessionPathA, "candidates/query", 1, a.Customer);
            await AssertPageAsync(client, b.Actor, b.Seller, sessionPathB, "candidates/query", 1, b.Customer);
            await Send(client, b.Actor, b.Seller, HttpMethod.Get, sessionPathA, null,
                HttpStatusCode.NotFound, "promotion.missing", "foreign-campaign-session-404");
            await Send(client, b.Actor, b.Seller, HttpMethod.Get, pathB + "/edit-sessions/" + sessionA, null,
                HttpStatusCode.NotFound, "promotion.missing", "foreign-session-own-campaign-404");

            // Rejected additions must not change the revision or commit any foreign membership.
            await Send(client, a.Actor, a.Seller, HttpMethod.Post, sessionPathA + "/delta",
                Delta(1, b.Customer), HttpStatusCode.NotFound, "promotion.missing", "foreign-customer-404");
            await Send(client, a.Actor, a.Seller, HttpMethod.Post, sessionPathA + "/delta",
                Delta(1, excludedCustomer), HttpStatusCode.NotFound, "promotion.missing", "foreign-market-404");
            var staged = await Send(client, a.Actor, a.Seller, HttpMethod.Post, sessionPathA + "/delta",
                Delta(1, a.Customer), HttpStatusCode.OK, null, "seller-A-delta-200");
            var state = staged.GetProperty("session");
            Assert.Equal(2L, state.GetProperty("revision").GetInt64());
            Assert.Equal(1, state.GetProperty("memberCount").GetInt32());
            Assert.Equal(1, staged.GetProperty("addedCount").GetInt32());
            await AssertPageAsync(client, a.Actor, a.Seller, sessionPathA, "selected/query", 2, a.Customer);
            Assert.Empty(await CommittedIdsAsync(connection, a.Campaign));
            var confirm = await Send(client, a.Actor, a.Seller, HttpMethod.Post, sessionPathA + "/confirm",
                new { expectedRevision = 2L }, HttpStatusCode.OK, null, "seller-A-confirm-200");
            Assert.Equal("confirmed", confirm.GetProperty("state").GetString());
            Assert.Equal(3L, confirm.GetProperty("committedCampaignRevision").GetInt64());
            Assert.Equal(2L, confirm.GetProperty("committedSetRevision").GetInt64());
            Assert.Equal(new[] { a.Customer }, await CommittedIdsAsync(connection, a.Campaign));

            var committed = "/committed/include/" + a.Criterion;
            await AssertCommittedAsync(client, a.Actor, a.Seller, pathA + committed);
            var adminPath = "/v1/admin/promotion-campaigns/" + a.Campaign + "/seller/" +
                a.Seller + "/customer-targeting";
            await AssertCommittedAsync(client, admin, null, adminPath + committed);
            var adminSession = await BeginAsync(client, admin, null, adminPath, a.Criterion, 3, 2);
            var adminSessionPath = adminPath + "/edit-sessions/" + adminSession;
            await AssertPageAsync(client, admin, null, adminSessionPath, "selected/query", 1, a.Customer);
            await CancelAsync(client, admin, null, adminSessionPath, 1, "admin-independent-cancel");

            var reopen = await BeginAsync(client, a.Actor, a.Seller, pathA, a.Criterion, 3, 2);
            var reopenPath = pathA + "/edit-sessions/" + reopen;
            await AssertPageAsync(client, a.Actor, a.Seller, reopenPath, "selected/query", 1, a.Customer);
            var cleared = await Send(client, a.Actor, a.Seller, HttpMethod.Post, reopenPath + "/clear",
                new { expectedRevision = 1L, operationId = Guid.NewGuid() }, HttpStatusCode.OK, null, "clear-staged");
            Assert.Equal(0, cleared.GetProperty("session").GetProperty("memberCount").GetInt32());
            await CancelAsync(client, a.Actor, a.Seller, reopenPath, 2, "seller-cancel");
            await AssertCommittedAsync(client, a.Actor, a.Seller, pathA + committed);
            Assert.Equal(new[] { a.Customer }, await CommittedIdsAsync(connection, a.Campaign));
            var preview = await Send(client, b.Actor, b.Seller, HttpMethod.Post, pathB + "/matching/preview",
                Query, HttpStatusCode.OK, null, "seller-B-matching-preview");
            Assert.Equal(1, preview.GetProperty("matchingCount").GetInt32());
            var all = await Send(client, b.Actor, b.Seller, HttpMethod.Post, sessionPathB + "/select-all",
                new { operationId = Guid.NewGuid(), expectedRevision = 1L, expectedMatchingCount = 1,
                    confirmedFingerprint = preview.GetProperty("fingerprint").GetString(), query = Query },
                HttpStatusCode.OK, null, "seller-B-select-all");
            Assert.Equal(1, all.GetProperty("addedCount").GetInt32());
            var allRevision = all.GetProperty("session").GetProperty("revision").GetInt64();
            await AssertPageAsync(client, b.Actor, b.Seller, sessionPathB, "selected/query", allRevision, b.Customer);
            Assert.Empty(await CommittedIdsAsync(connection, b.Campaign));
            var confirmedB = await Send(client, b.Actor, b.Seller, HttpMethod.Post, sessionPathB + "/confirm",
                new { expectedRevision = allRevision }, HttpStatusCode.OK, null, "seller-B-confirm");
            Assert.Equal("confirmed", confirmedB.GetProperty("state").GetString());
            Assert.Equal(new[] { b.Customer }, await CommittedIdsAsync(connection, b.Campaign));
            Assert.Equal(new[] { a.Customer }, await CommittedIdsAsync(connection, a.Campaign));
            output.WriteLine("Seller exact scoped membership, foreign customer/market rejection, independent admin read and persisted cancellation verified.");
        }
        finally
        {
            // No shared tuples were written; dispose the private Host at method exit.
            await CleanupAsync(connection, a, b, deniedActor, excludedCustomer, excludedCheckout, excludedOrder);
            File.Delete(journal);
            output.WriteLine("Independent fixture cleanup verified: all owned rows absent.");
        }
    }

    /// <summary>
    /// B06: a mixed include+exclude tree with real owner classifications persists exact nodes and sides,
    /// reopens independently, and later saves fail closed under a stale revision, a wrong trusted market,
    /// a missing market or a retired reference. The correct-scope save is the same route/body shape the UI sends.
    /// </summary>
    [SkippableFact]
    public async Task Seller_mixed_include_exclude_tree_persists_exact_nodes_and_rejects_wrong_or_missing_market()
    {
        Skip.If(Environment.GetEnvironmentVariable("TOOBA_S06_SELLER_OPT_IN") !=
            "CONFIRMED_SHARED_DEV_FIXTURE", "Requires explicit shared DEV fixture approval.");
        Assert.Equal("1", Environment.GetEnvironmentVariable("TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP"));
        Assert.NotEqual("1", Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH"));
        Assert.Equal("CONFIRMED_SINGLESTORE_ONLY", Env("TOOBA_S06_SELLER_RUNTIME_GUARD"));
        var connection = await VerifyTargetAsync();
        var market = Env("TOOBA_S06_SELLER_MARKET");
        Assert.True(market.Length <= 16 && market == market.Trim());
        var otherMarket = market == "IR" ? "TR" : "IR";
        var journal = Path.GetFullPath(Env("TOOBA_S06_SELLER_FIXTURE_JOURNAL"));
        Assert.False(File.Exists(journal), "Prior fixture journal exists; reconcile it before any new writes.");
        var a = OwnerFixture.Create();
        var b = OwnerFixture.Create();
        var deniedActor = Guid.NewGuid();
        var excludedCustomer = Guid.NewGuid();
        var excludedCheckout = Guid.NewGuid();
        var excludedOrder = Guid.NewGuid();
        var level = Guid.NewGuid();
        var group = Guid.NewGuid();

        await using var factory = new FixtureHost(connection);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false, HandleCookies = false
        });
        client.Timeout = TimeSpan.FromSeconds(60);
        var engine = factory.Services.GetRequiredService<InMemoryAuthorizationAdapter>();
        Assert.Same(engine, factory.Services.GetRequiredService<IAuthorizationService>());

        var manifest = JsonSerializer.Serialize(new
        {
            database = "tooba_marketplace", systemId = Env("TOOBA_S06_AUTH_PG_SYSTEM_ID"),
            market, otherMarket, a, b, deniedActor, excludedCustomer, excludedCheckout, excludedOrder,
            audience = new[] { level, group }
        });
        await using (var stream = new FileStream(journal, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        {
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(manifest);
            await writer.FlushAsync();
            stream.Flush(flushToDisk: true);
        }
        try
        {
            await SeedAsync(connection, a, b, market, otherMarket, excludedCustomer, excludedCheckout, excludedOrder);
            await MemberAsync(engine, a.Actor, a.Seller);

            // Real seller-owned active classifications admitted by the owner module during save.
            Guid defaultLanguage;
            await using (var locale = new LocalizationDbContext(Options<LocalizationDbContext>(connection, LocalizationDbContext.Schema)))
                defaultLanguage = await locale.Languages.Where(x => x.IsActive && x.IsDefault).Select(x => x.LanguageId).SingleAsync();
            var now = DateTimeOffset.UtcNow;
            await using (var db = new CustomerAudienceDbContext(Options<CustomerAudienceDbContext>(connection, CustomerAudienceDbContext.Schema)))
            {
                db.Masters.Add(AudienceMaster.Create(level, new(null, market, a.Seller),
                    AudienceReferenceKind.MembershipLevel, "S08B-L-" + level.ToString("N")[..12],
                    [new(defaultLanguage, "S08B level")], now));
                db.Masters.Add(AudienceMaster.Create(group, new(null, market, a.Seller),
                    AudienceReferenceKind.CustomerGroup, "S08B-G-" + group.ToString("N")[..12],
                    [new(defaultLanguage, "S08B group")], now));
                await db.SaveChangesAsync();
            }

            var path = SellerPath(a.Campaign);
            object MixedTree(long revision) => new
            {
                expectedCampaignRevision = revision,
                definition = new
                {
                    mode = "selected",
                    nodes = new object[]
                    {
                        new { id = a.Include, parentId = (Guid?)null, side = "include", sortOrder = 0, kind = "group", @operator = "all" },
                        new { id = a.Exclude, parentId = (Guid?)null, side = "exclude", sortOrder = 0, kind = "group", @operator = "any" },
                        new { id = a.Criterion, parentId = (Guid?)a.Include, side = "include", sortOrder = 0, kind = "direct_customer", @operator = "in" },
                        new { id = level, parentId = (Guid?)a.Include, side = "include", sortOrder = 1, kind = "membership_level", @operator = "in" },
                        // The exclusion is a direct child of the exclude root: no nested exclude group.
                        new { id = group, parentId = (Guid?)a.Exclude, side = "exclude", sortOrder = 0, kind = "customer_group", @operator = "in" }
                    }
                }
            };
            // The correct-scope save is byte-identical to the UI editor's PUT for the same owner, actor and revision.
            var saved = await Send(client, a.Actor, a.Seller, HttpMethod.Put, path + "/tree", MixedTree(1),
                HttpStatusCode.OK, null, "mixed-save-200");
            Assert.Equal(2L, saved.GetProperty("campaignRevision").GetInt64());
            output.WriteLine("mixed-save-response: " + saved.GetRawText());

            // Independent reopen from a fresh Host/factory instance reads the exact persisted topology.
            await using (var reopened = new FixtureHost(connection))
            {
                using var reopenClient = reopened.CreateClient(new WebApplicationFactoryClientOptions
                {
                    AllowAutoRedirect = false, HandleCookies = false
                });
                var reopenEngine = reopened.Services.GetRequiredService<InMemoryAuthorizationAdapter>();
                await MemberAsync(reopenEngine, a.Actor, a.Seller);
                var read = await Send(reopenClient, a.Actor, a.Seller, HttpMethod.Get, path + "/tree", null,
                    HttpStatusCode.OK, null, "independent-reopen-200");
                Assert.Equal(2L, read.GetProperty("campaignRevision").GetInt64());
                var definition = read.GetProperty("definition");
                Assert.Equal("selected", definition.GetProperty("mode").GetString());
                var nodes = definition.GetProperty("nodes").EnumerateArray().ToArray();
                Assert.Equal(5, nodes.Length);
                AssertNode(nodes, a.Include, null, "include", "group");
                AssertNode(nodes, a.Exclude, null, "exclude", "group");
                AssertNode(nodes, a.Criterion, a.Include, "include", "direct_customer");
                AssertNode(nodes, level, a.Include, "include", "membership_level");
                // The persisted exclusion leaf is the exact owner reference on the exclude side.
                AssertNode(nodes, group, a.Exclude, "exclude", "customer_group");
                output.WriteLine("independent-reopen-response: " + read.GetRawText());
            }

            // A stale campaign revision never overwrites the persisted tree.
            await Send(client, a.Actor, a.Seller, HttpMethod.Put, path + "/tree", MixedTree(1),
                HttpStatusCode.Conflict, "promotion.authoring.revision_conflict", "stale-save-409");

            // A different trusted market for the same campaign fails closed instead of re-scoping it.
            await using (var wrong = new FixtureHost(connection, otherMarket))
            {
                using var wrongClient = wrong.CreateClient(new WebApplicationFactoryClientOptions
                {
                    AllowAutoRedirect = false, HandleCookies = false
                });
                await MemberAsync(wrong.Services.GetRequiredService<InMemoryAuthorizationAdapter>(), a.Actor, a.Seller);
                await Send(wrongClient, a.Actor, a.Seller, HttpMethod.Put, path + "/tree", MixedTree(2),
                    HttpStatusCode.BadRequest, "campaign.validation", "wrong-market-save-400");
            }
            // No trusted market at all is also refused before any tree write.
            await using (var missing = new FixtureHost(connection, omitMarket: true))
            {
                using var missingClient = missing.CreateClient(new WebApplicationFactoryClientOptions
                {
                    AllowAutoRedirect = false, HandleCookies = false
                });
                await MemberAsync(missing.Services.GetRequiredService<InMemoryAuthorizationAdapter>(), a.Actor, a.Seller);
                await Send(missingClient, a.Actor, a.Seller, HttpMethod.Get, path + "/tree", null,
                    HttpStatusCode.ServiceUnavailable, "admin.authorization.unavailable", "missing-market-503");
            }

            // Retiring a referenced classification keeps historical display but blocks any new admission.
            await using (var db = new CustomerAudienceDbContext(Options<CustomerAudienceDbContext>(connection, CustomerAudienceDbContext.Schema)))
            {
                var master = await db.Masters.SingleAsync(x => x.Id == group);
                master.Retire(1, DateTimeOffset.UtcNow);
                await db.SaveChangesAsync();
            }
            var historical = await Send(client, a.Actor, a.Seller, HttpMethod.Get, path + "/tree", null,
                HttpStatusCode.OK, null, "retired-historical-read-200");
            AssertNode(historical.GetProperty("definition").GetProperty("nodes").EnumerateArray().ToArray(),
                group, a.Exclude, "exclude", "customer_group");
            await Send(client, a.Actor, a.Seller, HttpMethod.Put, path + "/tree", MixedTree(2),
                HttpStatusCode.BadRequest, "campaign.validation", "retired-not-admitted-400");
            output.WriteLine("Mixed include/exclude persistence, stale/wrong/missing-market rejection and retired discipline verified.");
        }
        finally
        {
            var errors = new List<Exception>();
            try { await CleanupAsync(connection, a, b, deniedActor, excludedCustomer, excludedCheckout, excludedOrder); }
            catch (Exception ex) { errors.Add(ex); }
            try
            {
                await using var db = new CustomerAudienceDbContext(Options<CustomerAudienceDbContext>(connection, CustomerAudienceDbContext.Schema));
                await using var tx = await db.Database.BeginTransactionAsync();
                Guid[] ids = [level, group];
                await db.Set<AudienceMasterLabel>().Where(x => ids.Contains(x.MasterId)).ExecuteDeleteAsync();
                await db.Masters.Where(x => ids.Contains(x.Id)).ExecuteDeleteAsync();
                await tx.CommitAsync();
                Assert.False(await db.Masters.AnyAsync(x => ids.Contains(x.Id)));
            }
            catch (Exception ex) { errors.Add(ex); }
            if (errors.Count != 0)
                throw new AggregateException("Fixture cleanup incomplete: retain local journal; no rerun before recovery.", errors);
            File.Delete(journal);
            output.WriteLine("Independent mixed-tree fixture cleanup verified.");
        }
    }

    private static void AssertNode(JsonElement[] nodes, Guid id, Guid? parentId, string side, string kind)
    {
        var node = Assert.Single(nodes.Where(x => x.GetProperty("id").GetGuid() == id));
        Assert.Equal(side, node.GetProperty("side").GetString());
        Assert.Equal(kind, node.GetProperty("kind").GetString());
        if (parentId is { } parent)
        {
            Assert.Equal(parent, node.GetProperty("parentId").GetGuid());
        }
        else
        {
            Assert.False(node.TryGetProperty("parentId", out var value) && value.ValueKind != JsonValueKind.Null,
                "A root node has no persisted parent.");
        }
    }

    private async Task<Guid> StartAsync(HttpClient client, OwnerFixture f)
    {
        var tree = await Send(client, f.Actor, f.Seller, HttpMethod.Put, SellerPath(f.Campaign) + "/tree",
            new { expectedCampaignRevision = 1L, definition = new { mode = "selected", nodes = new[]
            {
                new { id = f.Include, parentId = (Guid?)null, side = "include", sortOrder = 0, kind = "group", @operator = "all" },
                new { id = f.Exclude, parentId = (Guid?)null, side = "exclude", sortOrder = 0, kind = "group", @operator = "any" },
                new { id = f.Criterion, parentId = (Guid?)f.Include, side = "include", sortOrder = 0, kind = "direct_customer", @operator = "in" }
            } } }, HttpStatusCode.OK, null, "save-tree");
        Assert.Equal(2L, tree.GetProperty("campaignRevision").GetInt64());
        return await BeginAsync(client, f.Actor, f.Seller, SellerPath(f.Campaign), f.Criterion, 2, 0);
    }

    private async Task<Guid> BeginAsync(HttpClient client, Guid actor, Guid? seller, string path,
        Guid criterion, long campaignRevision, long setRevision)
    {
        var body = await Send(client, actor, seller, HttpMethod.Post, path + "/edit-sessions",
            new { requestId = Guid.NewGuid(), side = "include", criterionId = criterion,
                expectedCampaignRevision = campaignRevision, expectedSetRevision = setRevision },
            HttpStatusCode.OK, null, "begin-session");
        Assert.Equal(1L, body.GetProperty("revision").GetInt64());
        return body.GetProperty("sessionId").GetGuid();
    }

    private async Task AssertPageAsync(HttpClient client, Guid actor, Guid? seller, string path,
        string operation, long revision, Guid expected)
    {
        var body = await Send(client, actor, seller, HttpMethod.Post, path + "/" + operation,
            new { expectedRevision = revision, query = Query }, HttpStatusCode.OK, null, operation);
        Assert.Equal(1, body.GetProperty("totalCount").GetInt32());
        Assert.Equal(revision, body.GetProperty("sessionRevision").GetInt64());
        Assert.Equal(expected, Assert.Single(body.GetProperty("rows").EnumerateArray()).GetProperty("customerUserId").GetGuid());
    }

    private async Task AssertCommittedAsync(HttpClient client, Guid actor, Guid? seller, string path)
    {
        var body = await Send(client, actor, seller, HttpMethod.Get, path, null, HttpStatusCode.OK, null, "committed-reread");
        Assert.Equal(1, body.GetProperty("memberCount").GetInt32());
        Assert.Equal(3L, body.GetProperty("campaignRevision").GetInt64());
        Assert.Equal(2L, body.GetProperty("setRevision").GetInt64());
    }

    private async Task CancelAsync(HttpClient client, Guid actor, Guid? seller, string path, long revision, string label)
    {
        var body = await Send(client, actor, seller, HttpMethod.Post, path + "/cancel",
            new { expectedRevision = revision }, HttpStatusCode.OK, null, label);
        Assert.Equal("cancelled", body.GetProperty("state").GetString());
    }

    private async Task<JsonElement> Send(HttpClient client, Guid actor, Guid? seller, HttpMethod method,
        string path, object? body, HttpStatusCode expected, string? code, string label)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Host = "alpha.localhost";
        request.Headers.Add("X-Tooba-Dev-Actor-User-Id", actor.ToString("D"));
        if (seller.HasValue) request.Headers.Add("X-Tooba-Seller-Party-Id", seller.Value.ToString("D"));
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var actualCode = json.RootElement.TryGetProperty("errorCode", out var error) ? error.GetString() : null;
        output.WriteLine($"{label}: {(int)response.StatusCode} {actualCode}");
        Assert.Equal(expected, response.StatusCode);
        if (code is not null) Assert.Equal(code, actualCode);
        return json.RootElement.Clone();
    }

    private static object Delta(long revision, Guid id) => new
    {
        operationId = Guid.NewGuid(), expectedRevision = revision, add = new[] { id }, remove = Array.Empty<Guid>()
    };

    private static string SellerPath(Guid campaign) => "/v1/seller/promotion-campaigns/" + campaign + "/customer-targeting";

    private static Task MemberAsync(IAuthorizationTupleWriter writer, Guid actor, Guid seller) =>
        writer.WriteAsync(new AuthorizationRelationshipWrite
        {
            Subject = AuthorizationSubject.ForUser(actor),
            Resource = new AuthorizationResource { Type = AuthorizationObjectTypes.Party, Id = seller.ToString("D") },
            Relation = AuthorizationRelations.Member
        }, CancellationToken.None);

    private sealed record OwnerFixture(Guid Seller, Guid Actor, Guid Role, Guid Customer, Guid Checkout,
        Guid Order, Guid Campaign, Guid Include, Guid Exclude, Guid Criterion)
    {
        internal static OwnerFixture Create() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    }

    private static async Task SeedAsync(string connection, OwnerFixture a, OwnerFixture b, string market,
        string otherMarket, Guid excludedCustomer, Guid excludedCheckout, Guid excludedOrder)
    {
        var now = DateTimeOffset.UtcNow;
        // Test-only EF fixture setup using owning contexts, not a replacement effective-access reader.
        // No general bootstrap, existing role changes, audit/event publication or application-wide seed.
        await using (var db = AccessDb(connection))
        {
            foreach (var owner in new[] { a, b })
            {
                db.Roles.Add(new AccessRole
                {
                    Id = owner.Role, OwnerScopeKind = AccessOwnerScopeKind.Seller, OwnerScopeId = owner.Seller,
                    Code = "s06-fixture-" + owner.Role.ToString("N"), Name = "S06 disposable fixture",
                    Description = "S06 test-only owner scope", CreatedAt = now, UpdatedAt = now
                });
                db.Assignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(), UserId = owner.Actor, RoleId = owner.Role,
                    OwnerScopeKind = AccessOwnerScopeKind.Seller, OwnerScopeId = owner.Seller, AssignedAt = now
                });
                foreach (var permission in Permissions)
                {
                    db.RolePermissions.Add(new RolePermission
                    {
                        Id = Guid.NewGuid(), RoleId = owner.Role, PermissionId = permission,
                        ScopeKind = AccessScopeKind.GlobalWithinOwner, Enabled = true
                    });
                    db.SellerCeilings.Add(new PlatformSellerCeiling
                    {
                        Id = Guid.NewGuid(), SellerPartyId = owner.Seller, PermissionId = permission,
                        ScopeKind = AccessScopeKind.GlobalWithinOwner, Enabled = true, UpdatedAt = now
                    });
                }
            }
            await db.SaveChangesAsync();
        }
        await using (var db = OrderDb(connection))
        {
            db.Checkouts.Add(MakeCheckout(a.Checkout, a.Order, a.Seller, a.Customer, market, now));
            db.Checkouts.Add(MakeCheckout(b.Checkout, b.Order, b.Seller, b.Customer, market, now));
            db.Checkouts.Add(MakeCheckout(excludedCheckout, excludedOrder, a.Seller, excludedCustomer, otherMarket, now));
            await db.SaveChangesAsync();
        }
        await using (var db = PromotionDb(connection))
        {
            foreach (var f in new[] { a, b })
                db.Add(CommercialCampaign.CreateDraft(f.Campaign, f.Seller, "S06-FIXTURE-" + f.Campaign, now, null, now));
            await db.SaveChangesAsync();
        }
    }

    private static CheckoutGroup MakeCheckout(Guid id, Guid orderId, Guid seller, Guid customer, string market, DateTimeOffset now)
    {
        var line = OrderLine.FromCheckout(orderId, Guid.NewGuid(), Guid.NewGuid(), seller,
            1m, 1000m, "IRR", true, Guid.NewGuid(), null, "Taxable", 0m, 0m, 1000m, null,
            unitCodeSnapshot: "kg", quantityDecimalPlacesSnapshot: 2);
        var order = SellerOrder.Open(id, seller, ("S06-" + orderId.ToString("N"))[..20],
            OrderMode.OnlinePurchase, "IRR", [line]);
        order.Cancel(); // terminal fixture; never open payment/fulfilment work
        var checkout = CheckoutGroup.Submit(id, "s06-" + id.ToString("N"), Guid.NewGuid(),
            OrderMode.OnlinePurchase, null, customer, market, "IRR", SalesChannel.Marketplace, [order], now,
            recipientName: "S06 disposable fixture");
        checkout.ClearDomainEvents();
        return checkout;
    }

    private static async Task<Guid[]> CommittedIdsAsync(string connection, Guid campaign)
    {
        await using var db = PromotionDb(connection);
        return await (from m in db.Set<CampaignCustomerSelectionMember>().AsNoTracking()
            join s in db.Set<CampaignCustomerSelectionSet>().AsNoTracking() on m.SelectionSetId equals s.SelectionSetId
            where s.CampaignId == campaign
            orderby m.CustomerUserId
            select m.CustomerUserId).ToArrayAsync();
    }

    private static async Task CleanupAsync(string connection, OwnerFixture a, OwnerFixture b, Guid denied,
        Guid excludedCustomer, Guid excludedCheckout, Guid excludedOrder)
    {
        Guid[] campaigns = [a.Campaign, b.Campaign];
        Guid[] roles = [a.Role, b.Role];
        Guid[] sellers = [a.Seller, b.Seller];
        Guid[] checkouts = [a.Checkout, b.Checkout, excludedCheckout];
        Guid[] sessions = [], sets = [];
        var errors = new List<Exception>();
        // Independent module cleanup attempts: a failure in Promotion must not prevent
        // the removal of temporary grants or Order rows. Keep the recovery journal on any failure.
        try
        {
            await using var db = AccessDb(connection);
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Assignments.Where(x => roles.Contains(x.RoleId)).ExecuteDeleteAsync();
            await db.RolePermissions.Where(x => roles.Contains(x.RoleId)).ExecuteDeleteAsync();
            await db.SellerCeilings.Where(x => sellers.Contains(x.SellerPartyId)).ExecuteDeleteAsync();
            await db.Roles.Where(x => roles.Contains(x.Id)).ExecuteDeleteAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex) { errors.Add(ex); }
        try
        {
            await using var db = PromotionDb(connection);
            await using var tx = await db.Database.BeginTransactionAsync();
            sessions = await db.Set<CampaignCustomerEditSession>().Where(x => campaigns.Contains(x.CampaignId))
                .Select(x => x.SessionId).ToArrayAsync();
            sets = await db.Set<CampaignCustomerSelectionSet>().Where(x => campaigns.Contains(x.CampaignId))
                .Select(x => x.SelectionSetId).ToArrayAsync();
            await db.Set<CampaignCustomerEditSession>().Where(x => campaigns.Contains(x.CampaignId)).ExecuteDeleteAsync();
            await db.Set<CampaignCustomerSelectionSet>().Where(x => campaigns.Contains(x.CampaignId)).ExecuteDeleteAsync();
            await db.Set<CampaignCustomerTargetTree>().Where(x => campaigns.Contains(x.CampaignId)).ExecuteDeleteAsync();
            await db.Set<CommercialCampaign>().Where(x => campaigns.Contains(x.CampaignId)).ExecuteDeleteAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex) { errors.Add(ex); }
        try
        {
            await using var db = OrderDb(connection);
            await db.Checkouts.Where(x => checkouts.Contains(x.CheckoutId)).ExecuteDeleteAsync();
        }
        catch (Exception ex) { errors.Add(ex); }
        try
        {
            await AssertNoFixtureRowsAsync(connection, a, b, denied, excludedCustomer, excludedCheckout,
                excludedOrder, sessions, sets);
        }
        catch (Exception ex) { errors.Add(ex); }
        if (errors.Count != 0)
            throw new AggregateException("Fixture cleanup incomplete: retain local journal; no rerun before recovery.", errors);
    }

    private static async Task AssertNoFixtureRowsAsync(string connection, OwnerFixture a, OwnerFixture b,
        Guid denied, Guid excludedCustomer, Guid excludedCheckout, Guid excludedOrder, Guid[] sessions, Guid[] sets)
    {
        Guid[] campaigns = [a.Campaign, b.Campaign], roles = [a.Role, b.Role], sellers = [a.Seller, b.Seller],
            actors = [a.Actor, b.Actor, denied], customers = [a.Customer, b.Customer, excludedCustomer],
            checkouts = [a.Checkout, b.Checkout, excludedCheckout], orders = [a.Order, b.Order, excludedOrder];
        await using (var db = PromotionDb(connection))
        {
            Assert.False(await db.Set<CommercialCampaign>().AnyAsync(x => campaigns.Contains(x.CampaignId)));
            Assert.False(await db.Set<CampaignCustomerTargetTree>().AnyAsync(x => campaigns.Contains(x.CampaignId)));
            Assert.False(await db.Set<CampaignCustomerSelectionSet>().AnyAsync(x => campaigns.Contains(x.CampaignId)));
            Assert.False(await db.Set<CampaignCustomerEditSession>().AnyAsync(x => campaigns.Contains(x.CampaignId)));
            Assert.False(await db.Set<CampaignCustomerSelectionMember>().AnyAsync(x => customers.Contains(x.CustomerUserId)));
            Assert.False(await db.Set<CampaignCustomerEditMember>().AnyAsync(x => customers.Contains(x.CustomerUserId)));
            if (sessions.Length > 0)
            {
                Assert.False(await db.Set<CampaignCustomerMatchingOperation>().AnyAsync(x => sessions.Contains(x.SessionId)));
                Assert.False(await db.Set<CampaignCustomerEditMember>().AnyAsync(x => sessions.Contains(x.SessionId)));
            }
            if (sets.Length > 0)
                Assert.False(await db.Set<CampaignCustomerSelectionMember>().AnyAsync(x => sets.Contains(x.SelectionSetId)));
        }
        await using (var db = OrderDb(connection))
        {
            Assert.False(await db.Checkouts.AnyAsync(x => checkouts.Contains(x.CheckoutId) || customers.Contains(x.PlacedByUserId)));
            Assert.False(await db.SellerOrders.AnyAsync(x => orders.Contains(x.SellerOrderId) || sellers.Contains(x.SellerPartyId)));
            Assert.False(await db.Lines.AnyAsync(x => orders.Contains(x.SellerOrderId)));
        }
        await using (var db = AccessDb(connection))
        {
            Assert.False(await db.Roles.AnyAsync(x => roles.Contains(x.Id) || (x.OwnerScopeId.HasValue && sellers.Contains(x.OwnerScopeId.Value))));
            Assert.False(await db.Assignments.AnyAsync(x => roles.Contains(x.RoleId) || actors.Contains(x.UserId)));
            Assert.False(await db.RolePermissions.AnyAsync(x => roles.Contains(x.RoleId)));
            Assert.False(await db.SellerCeilings.AnyAsync(x => sellers.Contains(x.SellerPartyId)));
        }
    }

    private static AccessControlDbContext AccessDb(string connection) =>
        new(Options<AccessControlDbContext>(connection, AccessControlDbContext.Schema));
    private static OrderDbContext OrderDb(string connection) =>
        new(Options<OrderDbContext>(connection, OrderDbContext.Schema));
    private static PromotionDbContext PromotionDb(string connection) =>
        new(Options<PromotionDbContext>(connection, PromotionDbContext.Schema));

    private static DbContextOptions<T> Options<T>(string connection, string schema) where T : DbContext
    {
        var builder = new DbContextOptionsBuilder<T>();
        ToobaNpgsql.ConfigureModuleContext(builder, connection, schema, typeof(T));
        return builder.Options;
    }

    private static string Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException("Missing explicit DEV setting: " + name);

    private static async Task<string> VerifyTargetAsync()
    {
        var cs = new NpgsqlConnectionStringBuilder(Env("TOOBA_S06_AUTH_MARKETPLACE_CONNECTION"));
        Assert.True(int.TryParse(Env("TOOBA_S06_AUTH_PG_PORT"), out var port) && port is > 0 and <= 65535);
        var systemId = Env("TOOBA_S06_AUTH_PG_SYSTEM_ID");
        Assert.True(systemId.All(char.IsAsciiDigit));
        Assert.True(cs.Database == "tooba_marketplace" && cs.Port == port &&
            cs.Host is ("127.0.0.1" or "localhost" or "::1"), "Expected exact local DEV Marketplace target.");
        cs.Pooling = false;
        cs.ApplicationName = "tooba-s06-private-fixture";
        await using var connection = new NpgsqlConnection(cs.ConnectionString);
        await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT current_database(), current_setting('transaction_read_only'), system_identifier::text FROM pg_control_system()", connection);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("tooba_marketplace", reader.GetString(0));
        Assert.Equal("off", reader.GetString(1));
        Assert.Equal(systemId, reader.GetString(2));
        return cs.ConnectionString;
    }

    private sealed class FixtureHost(string connection, string? marketOverride = null, bool omitMarket = false)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(Environments.Development);
            builder.ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
            var settings = new Dictionary<string, string?>
            {
                ["Tooba:Edition"] = "Marketplace",
                ["Tooba:DeploymentId"] = "s06-private-seller-fixture",
                ["Tooba:Marketplace:ConnectionReference"] = "marketplace",
                ["Tooba:PostgreSQL:ConnectionReferences:marketplace"] = connection,
                ["Tooba:StoreCommerce:DefaultCurrency"] = "IRR",
                ["Tooba:StoreCommerce:SalesChannel"] = "Marketplace",
                ["Tooba:Authorization:Mode"] = "InMemory",
                ["Tooba:Authorization:ApplySchemaOnStartup"] = "false",
                ["Tooba:Outbox:Enabled"] = "false",
                ["Tooba:Messaging:Enabled"] = "false",
                ["Tooba:CartExpiry:Enabled"] = "false",
                ["Tooba:PaymentReconciliation:Enabled"] = "false",
                ["Payment:Mode"] = "Sandbox"
            };
            // The wrong/missing-market variants deliberately exercise the fail-closed scope guard.
            if (!omitMarket)
            {
                var market = marketOverride ?? Env("TOOBA_S06_SELLER_MARKET");
                settings["Tooba:StoreCommerce:Market"] = market;
                settings["Tooba:StoreCommerce:AllowedMarkets:0"] = market;
            }
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                foreach (var registration in services.Where(d => d.ServiceType == typeof(IHostedService)
                    && d.ImplementationType?.FullName != "Microsoft.AspNetCore.Hosting.GenericWebHostService").ToArray())
                    services.Remove(registration);
                services.RemoveAll<IAuthorizationService>();
                services.RemoveAll<IAuthorizationTupleWriter>();
                services.AddSingleton<IAuthorizationService>(sp => sp.GetRequiredService<InMemoryAuthorizationAdapter>());
                services.AddSingleton<IAuthorizationTupleWriter>(sp => sp.GetRequiredService<InMemoryAuthorizationAdapter>());
            });
        }
    }
}
