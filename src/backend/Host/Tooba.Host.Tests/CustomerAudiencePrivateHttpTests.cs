using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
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
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Localization;
using Tooba.CustomerAudience.Endpoints.Errors;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.Localization.Infrastructure.Persistence;
using Tooba.Order.Contracts.Admin;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Party.Domain.Aggregates;
using Tooba.Party.Infrastructure.Persistence;
using Tooba.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace Tooba.Host.Tests;

// Real Program route composition via TestServer, real module-owned records and effective access,
// private InMemory authorization engine. Existing Development identity seam, not production authentication.
[Collection("PostgresSerial")]
public sealed class CustomerAudiencePrivateHttpTests(ITestOutputHelper output)
{
    private static readonly string[] Grants = ["customeraudience.view", "customeraudience.manage",
        "customeraudience.assign", "order.view"];

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Program_maps_exact_customer_audience_inventory_once(bool marketplace)
    {
        Skip.If(Environment.GetEnvironmentVariable("TOOBA_S08_HTTP_OPT_IN") != "CONFIRMED_DEV",
            "Requires explicit existing DEV fixture opt-in.");
        Assert.Equal("1", Environment.GetEnvironmentVariable("TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP"));
        Assert.NotEqual("1", Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH"));
        var connection = await VerifyTargetAsync(marketplace ? "tooba_marketplace" : "tooba_alpha");
        await using var factory = new PrivateFactory(marketplace, connection, Env("TOOBA_S08_HTTP_MARKET"));
        using var client = factory.CreateClient();
        var routes = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.Contains("/customer-audience", StringComparison.Ordinal) == true).ToArray();
        var owners = new[] { "/v1/admin/customer-audience", "/v1/admin/customer-audience/seller/{sellerPartyId:guid}",
            "/v1/seller/customer-audience" };
        var operations = new (string Path, string Method)[]
        {
            ("/references/{kind}", "GET"), ("/references/{kind}/resolve", "POST"),
            ("/references/{kind}", "POST"), ("/references/{kind}/{id:guid}/labels", "PUT"),
            ("/references/{kind}/{id:guid}/retire", "POST"), ("/references/{kind}/{id:guid}/reactivate", "POST"),
            ("/references/{kind}/{id:guid}/members", "GET"), ("/assignments/{customerUserId:guid}", "GET"),
            ("/assignments", "POST"), ("/assignments/bulk/preview", "POST"), ("/assignments/bulk/prepare", "POST"),
            ("/assignments/bulk/commit", "POST"), ("/assignments/bulk/cancel", "POST"),
            ("/assignment-candidates/query", "POST"), ("/assignment-candidates/hydrate", "POST")
        };
        var expected = owners.SelectMany(owner => operations.Select(op => owner + op.Path + " " + op.Method))
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        var actual = routes.SelectMany(route => route.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods
            .Select(method => route.RoutePattern.RawText + " " + method)).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(45, routes.Length);
        Assert.Equal(45, actual.Length);
        Assert.Equal(expected, actual);
        // Every bounded candidate route is owned by the same three explicit owner groups, never a fourth surface.
        Assert.Equal(6, actual.Count(x => x.Contains("/assignment-candidates/", StringComparison.Ordinal)));
        Assert.All(actual.Where(x => x.Contains("/assignment-candidates/", StringComparison.Ordinal)),
            x => Assert.Contains(owners, owner => x.StartsWith(owner + "/", StringComparison.Ordinal)));
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Real_module_routes_enforce_owner_grants_and_read_exact_members(bool marketplace)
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
        var tag = "S08" + Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var a = BusinessParty.CreateOrganization(tag + "A", null, now);
        var b = BusinessParty.CreateOrganization(tag + "B", null, now);
        a.GrantCapability("seller", now);
        b.GrantCapability("seller", now);
        var admin = new Actor(Guid.NewGuid(), Guid.NewGuid(), null);
        var sellerA = new Actor(Guid.NewGuid(), Guid.NewGuid(), a.PartyId);
        var sellerB = new Actor(Guid.NewGuid(), Guid.NewGuid(), b.PartyId);
        var denied = Guid.NewGuid();
        var actors = marketplace ? new[] { admin, sellerA, sellerB } : new[] { admin };
        var customers = Enumerable.Range(0, 21).Select(_ => NewCustomer(a.PartyId, market, tag + "A")).ToArray();
        var foreign = NewCustomer(b.PartyId, market, tag + "B");
        var foreignMarket = NewCustomer(a.PartyId, otherMarket, tag + "A");
        var all = customers.Concat(new[] { foreign, foreignMarket }).ToArray();
        var platformGroup = Guid.NewGuid();
        var platformLevel = Guid.NewGuid();
        var groupA = Guid.NewGuid();
        var groupB = Guid.NewGuid();
        var foreignGroup = Guid.NewGuid();
        var groups = marketplace ? new[] { platformGroup, platformLevel, groupA, groupB, foreignGroup } : new[] { platformGroup, platformLevel, foreignGroup };
        var roleIds = actors.Select(x => x.Role).ToArray();
        var sellerIds = new[] { a.PartyId, b.PartyId };
        var customerIds = all.Select(x => x.User).ToArray();
        var checkoutIds = all.Select(x => x.Checkout).ToArray();

        await using var factory = new PrivateFactory(marketplace, connection, market);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        var engine = factory.Services.GetRequiredService<AuthorizationSwitch>();
        Assert.Same(engine, factory.Services.GetRequiredService<IAuthorizationService>());
        var journal = Path.Combine(Path.GetTempPath(), "tooba-s08-http-" + dbName + ".json");
        Assert.False(File.Exists(journal), "Prior fixture journal exists; recover only these exact IDs before any new writes.");
        await using (var file = new FileStream(journal, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        {
            await JsonSerializer.SerializeAsync(file, new { dbName, market, tag, roles = roleIds, sellerIds, groups, customerIds, checkoutIds,
                actorIds = actors.Select(x => x.User).ToArray(), denied });
            await file.FlushAsync();
            file.Flush(true);
        }
        try
        {
            await using (var db = Db<PartyDbContext>(connection, PartyDbContext.Schema, x => new(x)))
            {
                db.Parties.AddRange(a, b);
                await db.SaveChangesAsync();
            }
            await using (var db = Db<AccessControlDbContext>(connection, AccessControlDbContext.Schema, x => new(x)))
            {
                foreach (var actor in actors)
                {
                    var kind = actor.Seller.HasValue ? AccessOwnerScopeKind.Seller : AccessOwnerScopeKind.Platform;
                    db.Roles.Add(new AccessRole { Id = actor.Role, TenantId = tenant, OwnerScopeKind = kind,
                        OwnerScopeId = actor.Seller, Code = tag + actor.Role.ToString("N")[..12], Name = tag,
                        CreatedAt = now, UpdatedAt = now });
                    db.Assignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = actor.User,
                        RoleId = actor.Role, OwnerScopeKind = kind, OwnerScopeId = actor.Seller, AssignedAt = now });
                    foreach (var permission in Grants)
                    {
                        Assert.True(PermissionCatalog.IsDelegable(permission));
                        db.RolePermissions.Add(new RolePermission { Id = Guid.NewGuid(), RoleId = actor.Role,
                            PermissionId = permission, ScopeKind = AccessScopeKind.GlobalWithinOwner, Enabled = true });
                        if (actor.Seller is { } seller)
                            db.SellerCeilings.Add(new PlatformSellerCeiling { Id = Guid.NewGuid(), SellerPartyId = seller,
                                PermissionId = permission, ScopeKind = AccessScopeKind.GlobalWithinOwner, Enabled = true, UpdatedAt = now });
                    }
                }
                await db.SaveChangesAsync();
            }
            await using (var db = Db<OrderDbContext>(connection, OrderDbContext.Schema, x => new(x)))
            {
                foreach (var customer in all) db.Checkouts.Add(MakeCheckout(customer, now));
                await db.SaveChangesAsync();
            }
            Guid language;
            string[] cultures;
            AudienceLabelValue[] registryLabels;
            await using (var db = Db<LocalizationDbContext>(connection, LocalizationDbContext.Schema, x => new(x)))
            {
                language = await db.Languages.Where(x => x.IsActive).OrderBy(x => x.SortOrder).Select(x => x.LanguageId).FirstAsync();
                cultures = await db.Languages.Where(x => x.IsActive).OrderBy(x => x.SortOrder).Select(x => x.Culture).ToArrayAsync();
                registryLabels = (await db.Languages.Where(x => x.IsActive)
                    .Select(x => new { x.LanguageId, x.Culture }).ToArrayAsync())
                    .Select(x => new AudienceLabelValue(x.LanguageId, tag + "-" + x.Culture)).ToArray();
            }
            await using (var db = Db<CustomerAudienceDbContext>(connection, CustomerAudienceDbContext.Schema, x => new(x)))
            {
                db.Masters.Add(AudienceMaster.Create(platformGroup, new(tenant, market, null),
                    AudienceReferenceKind.CustomerGroup, "G" + platformGroup.ToString("N"), registryLabels, now));
                db.Masters.Add(AudienceMaster.Create(platformLevel, new(tenant, market, null),
                    AudienceReferenceKind.MembershipLevel, "L" + platformLevel.ToString("N"), [new(language, tag)], now));
                db.Masters.Add(AudienceMaster.Create(foreignGroup, new(tenant, otherMarket, null),
                    AudienceReferenceKind.CustomerGroup, "G" + foreignGroup.ToString("N"), [new(language, tag)], now));
                if (marketplace)
                {
                    db.Masters.Add(AudienceMaster.Create(groupA, new(null, market, a.PartyId),
                        AudienceReferenceKind.CustomerGroup, "G" + groupA.ToString("N"), [new(language, tag)], now));
                    db.Masters.Add(AudienceMaster.Create(groupB, new(null, market, b.PartyId),
                        AudienceReferenceKind.CustomerGroup, "G" + groupB.ToString("N"), [new(language, tag)], now));
                }
                await db.SaveChangesAsync();
            }

            // Private real adapter tuples corresponding exactly to durable fixture roles and membership.
            await Write(engine, admin.User, AuthorizationObjectTypes.Tenant, tenant ?? "marketplace-platform", AuthorizationRelations.Member);
            foreach (var permission in Grants)
                await Write(engine, admin.User, AuthorizationObjectTypes.Permission, permission, AuthorizationRelations.Granted);
            if (marketplace)
            {
                await Write(engine, sellerA.User, AuthorizationObjectTypes.Party, a.PartyId.ToString("D"), AuthorizationRelations.Member);
                await Write(engine, sellerB.User, AuthorizationObjectTypes.Party, b.PartyId.ToString("D"), AuthorizationRelations.Member);
                await Write(engine, denied, AuthorizationObjectTypes.Party, a.PartyId.ToString("D"), AuthorizationRelations.Member);
            }
            const string platform = "/v1/admin/customer-audience";
            const string sellerPath = "/v1/seller/customer-audience";
            var ids = customers.Select(x => x.User).ToHashSet();
            // Real reference list and resolve use the same owner authority as the campaign picker.
            var list = await Send(client, admin, platform + "/references/CustomerGroup?search=" + tag,
                HttpMethod.Get, null, HttpStatusCode.OK);
            Assert.Equal(1, list.GetProperty("totalCount").GetInt32());
            Assert.Equal(platformGroup, Assert.Single(list.GetProperty("rows").EnumerateArray()).GetProperty("id").GetGuid());
            var resolvedGroup = await Send(client, admin, platform + "/references/CustomerGroup/resolve",
                HttpMethod.Post, new { ids = new[] { platformGroup } }, HttpStatusCode.OK);
            var resolvedRow = Assert.Single(resolvedGroup.EnumerateArray());
            Assert.Equal(platformGroup, resolvedRow.GetProperty("id").GetGuid());
            var actualLabels = resolvedRow.GetProperty("labels").EnumerateArray().ToDictionary(
                x => x.GetProperty("languageId").GetGuid(), x => x.GetProperty("text").GetString());
            Assert.Equal(registryLabels.Length, actualLabels.Count);
            Assert.All(registryLabels, label => Assert.Equal(label.Text, actualLabels[label.LanguageId]));
            var levels = await Send(client, admin, platform + "/references/MembershipLevel?search=" + tag,
                HttpMethod.Get, null, HttpStatusCode.OK);
            Assert.Equal(platformLevel, Assert.Single(levels.GetProperty("rows").EnumerateArray()).GetProperty("id").GetGuid());
            await Send(client, admin, platform + "/references/CustomerGroup/resolve", HttpMethod.Post,
                new { ids = new[] { foreignGroup } }, HttpStatusCode.NotFound, "customer-audience.missing");
            // Real filtered bulk lifecycle with exact fixture-only population, no other customer writes.
            await BulkAsync(client, admin, platform, platformGroup, tag + "A", ids.Count);
            await MembersAsync(client, admin, platform, platformGroup, tag + "A", ids);
            await Send(client, admin, platform + $"/assignments/{customers[0].User:D}", HttpMethod.Get, null, HttpStatusCode.OK);
            // The independent Order reference for candidate totals shares the fixture's lifetime.
            await using var orderScope = factory.Services.CreateAsyncScope();
            // Order resolves its connection from the trusted commerce context, exactly as an incoming request does.
            orderScope.ServiceProvider.GetRequiredService<ICommerceContextAssigner>().Assign(marketplace
                ? new CommerceContext(new EditionContext(ToobaEdition.Marketplace, "s08-private-http"), null,
                    new ConnectionReference("marketplace"), "s08-private-http")
                : OutboxTestContextFactory.SingleStore("store-alpha", "tenant-alpha", "s08-private-http"));
            var candidateSource = orderScope.ServiceProvider.GetRequiredService<IAdminCustomerSelectionSource>();
            await CandidateRoutesAsync(client, new AdminCustomerSelectionScope(marketplace ? a.PartyId : null, market),
                candidateSource, admin, marketplace ? sellerPath : null, platform, a.PartyId, tag, customers, foreign, foreignMarket,
                async (permission, enabled) =>
                {
                    await using var db = Db<AccessControlDbContext>(connection, AccessControlDbContext.Schema, x => new(x));
                    var grant = await db.RolePermissions.SingleAsync(x => x.RoleId == admin.Role && x.PermissionId == permission);
                    grant.Enabled = enabled;
                    await db.SaveChangesAsync();
                });
            await Send(client, admin, MemberPath(platform, foreignGroup), HttpMethod.Get, null, HttpStatusCode.NotFound, "customer-audience.missing");
            Assert.NotEmpty(cultures);
            using var localeScope = factory.Services.CreateScope();
            var localeResolver = localeScope.ServiceProvider.GetRequiredService<IRequestLocaleResolver>();
            var resource = new AudienceErrorResourceSet();
            foreach (var culture in cultures.Append("*"))
            {
                using var localized = new HttpRequestMessage(HttpMethod.Get, MemberPath(platform, foreignGroup));
                localized.Headers.Host = "alpha.localhost";
                localized.Headers.Add("X-Tooba-Dev-Actor-User-Id", admin.User.ToString("D"));
                localized.Headers.TryAddWithoutValidation("Accept-Language", culture);
                using var response = await client.SendAsync(localized);
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
                using var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                Assert.Equal("customer-audience.missing", error.RootElement.GetProperty("errorCode").GetString());
                var resolved = localeResolver.Resolve(culture);
                var expectedTitle = resource.GetString("customer-audience.missing", resolved);
                Assert.False(string.IsNullOrWhiteSpace(expectedTitle));
                Assert.Equal(expectedTitle, error.RootElement.GetProperty("title").GetString());
                output.WriteLine("Registry error key and localized title verified for requested locale " + culture + " -> " + resolved.Name);
            }
            await Send(client, admin, platform + "/assignments", HttpMethod.Post,
                new { action = "AddGroup", referenceId = platformGroup, customers = new[] { new { customerUserId = foreignMarket.User, revision = 0 } } },
                HttpStatusCode.NotFound, "customer-audience.missing");
            if (marketplace)
            {
                var sellerReferences = await Send(client, sellerA, sellerPath + "/references/CustomerGroup?search=" + tag,
                    HttpMethod.Get, null, HttpStatusCode.OK);
                Assert.Equal(1, sellerReferences.GetProperty("totalCount").GetInt32());
                Assert.Equal(groupA, Assert.Single(sellerReferences.GetProperty("rows").EnumerateArray()).GetProperty("id").GetGuid());
                await Send(client, sellerA, sellerPath + "/references/CustomerGroup/resolve", HttpMethod.Post,
                    new { ids = new[] { groupB } }, HttpStatusCode.NotFound, "customer-audience.missing");
                var adminSellerReferences = await Send(client, admin, platform + "/seller/" + a.PartyId.ToString("D")
                    + "/references/CustomerGroup?search=" + tag, HttpMethod.Get, null, HttpStatusCode.OK);
                Assert.Equal(groupA, Assert.Single(adminSellerReferences.GetProperty("rows").EnumerateArray()).GetProperty("id").GetGuid());
                await Send(client, new(denied, Guid.Empty, a.PartyId), sellerPath + "/references/CustomerGroup",
                    HttpMethod.Get, null, HttpStatusCode.Forbidden, "seller.authorization.denied");
                await BulkAsync(client, sellerA, sellerPath, groupA, tag + "A", ids.Count);
                await MembersAsync(client, sellerA, sellerPath, groupA, tag + "A", ids);
                await MembersAsync(client, admin, platform + "/seller/" + a.PartyId.ToString("D"), groupA, tag + "A", ids);
                await BulkAsync(client, sellerB, sellerPath, groupB, tag + "B", 1);
                await MembersAsync(client, sellerB, sellerPath, groupB, tag + "B", new HashSet<Guid> { foreign.User });
                await Send(client, sellerA, MemberPath(sellerPath, groupB), HttpMethod.Get, null, HttpStatusCode.NotFound, "customer-audience.missing");
                await Send(client, sellerA, sellerPath + $"/assignments/{foreign.User:D}", HttpMethod.Get, null, HttpStatusCode.NotFound, "customer-audience.missing");
                await Send(client, sellerA with { Seller = b.PartyId }, MemberPath(sellerPath, groupB), HttpMethod.Get, null, HttpStatusCode.Forbidden, "seller.authorization.denied");
                await Send(client, new(denied, Guid.Empty, a.PartyId), MemberPath(sellerPath, groupA), HttpMethod.Get, null, HttpStatusCode.Forbidden, "seller.authorization.denied");
                await Send(client, sellerA, sellerPath + "/assignments", HttpMethod.Post, new
                {
                    actor = sellerB.User, sellerPartyId = b.PartyId, market = otherMarket, action = "AddGroup",
                    referenceId = groupB, customers = new[] { new { customerUserId = foreign.User, revision = 0 } }
                }, HttpStatusCode.NotFound, "customer-audience.missing");
            }
            else
            {
                await Send(client, admin, MemberPath(platform + "/seller/" + a.PartyId.ToString("D"), platformGroup),
                    HttpMethod.Get, null, HttpStatusCode.NotFound, "customer-audience.missing");
            }

            // Revoked real durable grant, then scoped-only grant, then real private tuple denial/unavailable.
            await using (var db = Db<AccessControlDbContext>(connection, AccessControlDbContext.Schema, x => new(x)))
            {
                var grant = await db.RolePermissions.SingleAsync(x => x.RoleId == admin.Role && x.PermissionId == "order.view");
                grant.Enabled = false;
                await db.SaveChangesAsync();
                await Send(client, admin, platform + $"/assignments/{customers[0].User:D}", HttpMethod.Get, null, HttpStatusCode.Forbidden, "admin.authorization.denied");
                await Send(client, admin, MemberPath(platform, platformGroup), HttpMethod.Get, null, HttpStatusCode.Forbidden, "admin.authorization.denied");
                await Send(client, admin, platform + "/assignments/bulk/preview", HttpMethod.Post,
                    new { action = "AddGroup", referenceId = platformGroup, filter = Filter(tag + "A") },
                    HttpStatusCode.Forbidden, "admin.authorization.denied");
                grant.Enabled = true;
                grant.ScopeKind = AccessScopeKind.Category;
                grant.ScopeResourceId = Guid.NewGuid();
                await db.SaveChangesAsync();
                await Send(client, admin, MemberPath(platform, platformGroup), HttpMethod.Get, null, HttpStatusCode.Forbidden, "admin.authorization.denied");
                grant.ScopeKind = AccessScopeKind.GlobalWithinOwner;
                grant.ScopeResourceId = null;
                await db.SaveChangesAsync();
            }
            await Write(engine, admin.User, AuthorizationObjectTypes.Permission, "customeraudience.view", AuthorizationRelations.Granted, AuthorizationRelationshipOperation.Delete);
            await Send(client, admin, MemberPath(platform, platformGroup), HttpMethod.Get, null, HttpStatusCode.Forbidden, "admin.authorization.denied");
            await Write(engine, admin.User, AuthorizationObjectTypes.Permission, "customeraudience.view", AuthorizationRelations.Granted);
            await using (var db = Db<AccessControlDbContext>(connection, AccessControlDbContext.Schema, x => new(x)))
            {
                var manage = await db.RolePermissions.SingleAsync(x => x.RoleId == admin.Role && x.PermissionId == "customeraudience.manage");
                manage.Enabled = false;
                await db.SaveChangesAsync();
                await Send(client, admin, platform + "/references/CustomerGroup?search=" + tag, HttpMethod.Get, null, HttpStatusCode.OK);
                await Send(client, admin, platform + $"/references/CustomerGroup/{platformGroup:D}/retire",
                    HttpMethod.Post, new { expectedRevision = 1L }, HttpStatusCode.Forbidden, "admin.authorization.denied");
                manage.Enabled = true;
                await db.SaveChangesAsync();
            }
            engine.Fault = true;
            try
            {
                await Send(client, admin, MemberPath(platform, platformGroup), HttpMethod.Get, null, HttpStatusCode.ServiceUnavailable, "admin.authorization.unavailable");
                await Send(client, admin, platform + "/references/CustomerGroup", HttpMethod.Get, null,
                    HttpStatusCode.ServiceUnavailable, "admin.authorization.unavailable");
            }
            finally { engine.Fault = false; }
            await MembersAsync(client, admin, platform, platformGroup, tag + "A", ids);
            await BulkAsync(client, admin, platform, platformLevel, tag + "A", ids.Count, "SetLevel");
            await MembersAsync(client, admin, platform, platformLevel, tag + "A", ids, "MembershipLevel", 2);
            await MembersAsync(client, admin, platform, platformGroup, tag + "A", ids, "CustomerGroup", 2);
            await using (var db = Db<CustomerAudienceDbContext>(connection, CustomerAudienceDbContext.Schema, x => new(x)))
            {
                var periods = await db.Set<AudienceAssignmentPeriod>().AsNoTracking().Where(x => groups.Contains(x.ReferenceId)).ToArrayAsync();
                Assert.Equal(marketplace ? 64 : 42, periods.Length);
                Assert.True(ids.SetEquals(periods.Where(x => x.ReferenceId == platformLevel && x.Kind == AudienceReferenceKind.MembershipLevel).Select(x => x.CustomerUserId)));
                Assert.All(periods, p => { Assert.Null(p.To); Assert.NotEqual(foreignMarket.User, p.CustomerUserId); });
                Assert.True(ids.SetEquals(periods.Where(x => x.ReferenceId == platformGroup).Select(x => x.CustomerUserId)));
                if (marketplace)
                {
                    Assert.True(ids.SetEquals(periods.Where(x => x.ReferenceId == groupA).Select(x => x.CustomerUserId)));
                    Assert.Equal(foreign.User, Assert.Single(periods.Where(x => x.ReferenceId == groupB)).CustomerUserId);
                }
                Assert.Empty(await db.Set<AudienceBulkStagedCustomer>().Where(r => db.Set<AudienceBulkOperation>()
                    .Any(o => groups.Contains(o.ReferenceId ?? Guid.Empty) && o.OperationId == r.OperationId)).ToArrayAsync());
            }
            var retired = await Send(client, admin, platform + $"/references/CustomerGroup/{platformGroup:D}/retire",
                HttpMethod.Post, new { expectedRevision = 1L }, HttpStatusCode.OK);
            Assert.False(retired.GetProperty("isActive").GetBoolean());
            Assert.Equal(2L, retired.GetProperty("revision").GetInt64());
            await Send(client, admin, platform + $"/references/CustomerGroup/{platformGroup:D}/retire",
                HttpMethod.Post, new { expectedRevision = 1L }, HttpStatusCode.Conflict, "customer-audience.conflict");
            var activeList = await Send(client, admin, platform + "/references/CustomerGroup?search=" + tag,
                HttpMethod.Get, null, HttpStatusCode.OK);
            Assert.Equal(0, activeList.GetProperty("totalCount").GetInt32());
            var retiredResolve = await Send(client, admin, platform + "/references/CustomerGroup/resolve",
                HttpMethod.Post, new { ids = new[] { platformGroup } }, HttpStatusCode.OK);
            Assert.False(Assert.Single(retiredResolve.EnumerateArray()).GetProperty("isActive").GetBoolean());
        }
        finally
        {
            var errors = new List<Exception>();
            async Task Clean(Func<Task> work) { try { await work(); } catch (Exception ex) { errors.Add(ex); } }
            await Clean(async () =>
            {
                await using var db = Db<CustomerAudienceDbContext>(connection, CustomerAudienceDbContext.Schema, x => new(x));
                await using var tx = await db.Database.BeginTransactionAsync();
                var operations = db.Set<AudienceBulkOperation>().Where(x => groups.Contains(x.ReferenceId ?? Guid.Empty));
                var staged = db.Set<AudienceBulkStagedCustomer>().Where(r => operations.Any(o => o.OperationId == r.OperationId));
                await staged.ExecuteDeleteAsync(); await operations.ExecuteDeleteAsync();
                await db.Set<AudienceAssignmentPeriod>().Where(x => groups.Contains(x.ReferenceId)).ExecuteDeleteAsync();
                await db.Set<AudienceCustomerState>().Where(x => customerIds.Contains(x.CustomerUserId)).ExecuteDeleteAsync();
                await db.Set<AudienceMasterLabel>().Where(x => groups.Contains(x.MasterId)).ExecuteDeleteAsync();
                await db.Masters.Where(x => groups.Contains(x.Id)).ExecuteDeleteAsync();
                await tx.CommitAsync();
                Assert.False(await operations.AnyAsync());
                Assert.False(await db.Set<AudienceAssignmentPeriod>().AnyAsync(x => groups.Contains(x.ReferenceId)));
                Assert.False(await db.Set<AudienceCustomerState>().AnyAsync(x => customerIds.Contains(x.CustomerUserId)));
                Assert.False(await db.Masters.AnyAsync(x => groups.Contains(x.Id)));
            });
            await Clean(async () =>
            {
                await using var db = Db<AccessControlDbContext>(connection, AccessControlDbContext.Schema, x => new(x));
                await using var tx = await db.Database.BeginTransactionAsync();
                await db.Assignments.Where(x => roleIds.Contains(x.RoleId)).ExecuteDeleteAsync();
                await db.RolePermissions.Where(x => roleIds.Contains(x.RoleId)).ExecuteDeleteAsync();
                await db.SellerCeilings.Where(x => sellerIds.Contains(x.SellerPartyId)).ExecuteDeleteAsync();
                await db.Roles.Where(x => roleIds.Contains(x.Id)).ExecuteDeleteAsync();
                await tx.CommitAsync();
                Assert.False(await db.Roles.AnyAsync(x => roleIds.Contains(x.Id)));
                Assert.False(await db.Assignments.AnyAsync(x => roleIds.Contains(x.RoleId)));
                Assert.False(await db.RolePermissions.AnyAsync(x => roleIds.Contains(x.RoleId)));
                Assert.False(await db.SellerCeilings.AnyAsync(x => sellerIds.Contains(x.SellerPartyId)));
            });
            await Clean(async () =>
            {
                await using var db = Db<OrderDbContext>(connection, OrderDbContext.Schema, x => new(x));
                await db.Checkouts.Where(x => checkoutIds.Contains(x.CheckoutId)).ExecuteDeleteAsync();
                Assert.False(await db.Checkouts.AnyAsync(x => checkoutIds.Contains(x.CheckoutId)));
                Assert.False(await db.SellerOrders.AnyAsync(x => sellerIds.Contains(x.SellerPartyId)));
            });
            await Clean(async () =>
            {
                await using var db = Db<PartyDbContext>(connection, PartyDbContext.Schema, x => new(x));
                await db.Parties.Where(x => sellerIds.Contains(x.PartyId)).ExecuteDeleteAsync();
                Assert.False(await db.Parties.AnyAsync(x => sellerIds.Contains(x.PartyId)));
                Assert.False(await db.Capabilities.AnyAsync(x => sellerIds.Contains(x.PartyId)));
            });
            if (errors.Count != 0) throw new AggregateException("Fixture cleanup incomplete; journal retained.", errors);
            File.Delete(journal);
            output.WriteLine("Independent scoped fixture cleanup verified.");
        }
    }

    /// <summary>
    /// The real management lifecycle over the owner contract: creation with registry labels, active listing,
    /// label rename, stale-revision conflicts, retire/reactivate with independent rereads, retired-target
    /// rejection, stale assignment revisions and the current/closed assignment history.
    /// </summary>
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Real_module_management_lifecycle_round_trips_and_rejects_stale_or_retired(bool marketplace)
    {
        Skip.If(Environment.GetEnvironmentVariable("TOOBA_S08_HTTP_OPT_IN") != "CONFIRMED_DEV",
            "Requires explicit existing DEV fixture opt-in.");
        Assert.Equal("1", Environment.GetEnvironmentVariable("TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP"));
        Assert.NotEqual("1", Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH"));
        var dbName = marketplace ? "tooba_marketplace" : "tooba_alpha";
        var connection = await VerifyTargetAsync(dbName);
        var market = Env("TOOBA_S08_HTTP_MARKET");
        var tenant = marketplace ? null : "store-alpha";
        var tag = "S08" + Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var a = BusinessParty.CreateOrganization(tag + "A", null, now);
        a.GrantCapability("seller", now);
        var admin = new Actor(Guid.NewGuid(), Guid.NewGuid(), null);
        var customer = NewCustomer(a.PartyId, market, tag + "A");
        var roleIds = new[] { admin.Role };
        var sellerIds = new[] { a.PartyId };
        var customerIds = new[] { customer.User };
        var checkoutIds = new[] { customer.Checkout };
        var created = new List<Guid>();

        await using var factory = new PrivateFactory(marketplace, connection, market);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        // The same private real adapter tuples the admin surface requires beside the durable grants.
        var engine = factory.Services.GetRequiredService<AuthorizationSwitch>();
        await Write(engine, admin.User, AuthorizationObjectTypes.Tenant, tenant ?? "marketplace-platform", AuthorizationRelations.Member);
        foreach (var permission in Grants)
            await Write(engine, admin.User, AuthorizationObjectTypes.Permission, permission, AuthorizationRelations.Granted);
        var journal = Path.Combine(Path.GetTempPath(), "tooba-s08-http-mgmt-" + dbName + ".json");
        Assert.False(File.Exists(journal), "Prior fixture journal exists; recover only these exact IDs before any new writes.");
        async Task Journal()
        {
            await using var file = new FileStream(journal, FileMode.Create, FileAccess.Write, FileShare.Read);
            await JsonSerializer.SerializeAsync(file, new { dbName, market, tag, roles = roleIds, sellerIds,
                masters = created.ToArray(), customerIds, checkoutIds });
            await file.FlushAsync();
            file.Flush(true);
        }
        await Journal();
        try
        {
            await using (var db = Db<PartyDbContext>(connection, PartyDbContext.Schema, x => new(x)))
            {
                db.Parties.Add(a);
                await db.SaveChangesAsync();
            }
            await using (var db = Db<AccessControlDbContext>(connection, AccessControlDbContext.Schema, x => new(x)))
            {
                db.Roles.Add(new AccessRole { Id = admin.Role, TenantId = tenant, OwnerScopeKind = AccessOwnerScopeKind.Platform,
                    Code = tag + "R", Name = tag, CreatedAt = now, UpdatedAt = now });
                db.Assignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = admin.User,
                    RoleId = admin.Role, OwnerScopeKind = AccessOwnerScopeKind.Platform, AssignedAt = now });
                foreach (var permission in Grants)
                    db.RolePermissions.Add(new RolePermission { Id = Guid.NewGuid(), RoleId = admin.Role,
                        PermissionId = permission, ScopeKind = AccessScopeKind.GlobalWithinOwner, Enabled = true });
                await db.SaveChangesAsync();
            }
            await using (var db = Db<OrderDbContext>(connection, OrderDbContext.Schema, x => new(x)))
            {
                db.Checkouts.Add(MakeCheckout(customer, now));
                await db.SaveChangesAsync();
            }
            Guid defaultLanguage;
            string[] cultures;
            Guid[] activeLanguages;
            await using (var db = Db<LocalizationDbContext>(connection, LocalizationDbContext.Schema, x => new(x)))
            {
                defaultLanguage = await db.Languages.Where(x => x.IsActive && x.IsDefault).Select(x => x.LanguageId).SingleAsync();
                activeLanguages = await db.Languages.Where(x => x.IsActive).OrderBy(x => x.SortOrder).Select(x => x.LanguageId).Take(2).ToArrayAsync();
                cultures = await db.Languages.Where(x => x.IsActive).OrderBy(x => x.SortOrder).Select(x => x.Culture).ToArrayAsync();
            }
            // The default registry language must be present; a second active language exercises the registry list.
            var labelLanguages = new[] { defaultLanguage }.Concat(
                activeLanguages.Where(x => x != defaultLanguage).Take(1)).ToArray();
            Object[] Labels(string text) => labelLanguages.Select(id => (Object)new { languageId = id, text }).ToArray();

            const string platform = "/v1/admin/customer-audience";
            // 1. Creation through the real owner route: normalized code, registry labels, revision 1 and active.
            var group = await Send(client, admin, platform + "/references/CustomerGroup", HttpMethod.Post,
                new { code = "  " + tag + "g1  ", labels = Labels(tag + "-g1") }, HttpStatusCode.OK);
            var groupId = group.GetProperty("id").GetGuid(); created.Add(groupId);
            Assert.Equal(tag.ToUpperInvariant() + "G1", group.GetProperty("code").GetString());
            Assert.True(group.GetProperty("isActive").GetBoolean());
            Assert.Equal(1L, group.GetProperty("revision").GetInt64());
            Assert.Equal(activeLanguages.Length, group.GetProperty("labels").GetArrayLength());
            // Duplicate code is a conflict, never a second row.
            await Send(client, admin, platform + "/references/CustomerGroup", HttpMethod.Post,
                new { code = tag + "G1", labels = Labels(tag + "-dup") }, HttpStatusCode.Conflict, "customer-audience.conflict");
            // A label list without the default registry language is rejected as invalid, not stored partially.
            await Send(client, admin, platform + "/references/CustomerGroup", HttpMethod.Post,
                new { code = tag + "GX", labels = new[] { new { languageId = Guid.NewGuid(), text = tag } } },
                HttpStatusCode.BadRequest, "customer-audience.language_invalid");

            // 2. Active listing and resolve return the same independent state.
            var listed = await Send(client, admin, platform + "/references/CustomerGroup?search=" + tag + "G1", HttpMethod.Get, null, HttpStatusCode.OK);
            Assert.Equal(1, listed.GetProperty("totalCount").GetInt32());
            Assert.Equal(groupId, Assert.Single(listed.GetProperty("rows").EnumerateArray()).GetProperty("id").GetGuid());
            var resolved = await Send(client, admin, platform + "/references/CustomerGroup/resolve", HttpMethod.Post,
                new { ids = new[] { groupId } }, HttpStatusCode.OK);
            var resolvedRow = Assert.Single(resolved.EnumerateArray());
            Assert.All(resolvedRow.GetProperty("labels").EnumerateArray(),
                label => Assert.Equal(tag + "-g1", label.GetProperty("text").GetString()));

            // 3. Version-checked rename, then the stale revision is refused without a write.
            var renamed = await Send(client, admin, platform + $"/references/CustomerGroup/{groupId:D}/labels", HttpMethod.Put,
                new { expectedRevision = 1L, labels = Labels(tag + "-g1b") }, HttpStatusCode.OK);
            Assert.Equal(2L, renamed.GetProperty("revision").GetInt64());
            var reread = await Send(client, admin, platform + "/references/CustomerGroup/resolve", HttpMethod.Post,
                new { ids = new[] { groupId } }, HttpStatusCode.OK);
            Assert.All(Assert.Single(reread.EnumerateArray()).GetProperty("labels").EnumerateArray(),
                label => Assert.Equal(tag + "-g1b", label.GetProperty("text").GetString()));
            await Send(client, admin, platform + $"/references/CustomerGroup/{groupId:D}/labels", HttpMethod.Put,
                new { expectedRevision = 1L, labels = Labels(tag + "-stale") }, HttpStatusCode.Conflict, "customer-audience.conflict");

            // 4. Two membership levels drive the assignment/history lifecycle for the admitted customer.
            var levelOne = await Send(client, admin, platform + "/references/MembershipLevel", HttpMethod.Post,
                new { code = tag + "L1", labels = Labels(tag + "-l1") }, HttpStatusCode.OK);
            var levelTwo = await Send(client, admin, platform + "/references/MembershipLevel", HttpMethod.Post,
                new { code = tag + "L2", labels = Labels(tag + "-l2") }, HttpStatusCode.OK);
            var levelOneId = levelOne.GetProperty("id").GetGuid(); var levelTwoId = levelTwo.GetProperty("id").GetGuid();
            created.Add(levelOneId); created.Add(levelTwoId);
            await Journal();

            object Assign(string action, Guid? reference, long revision) =>
                new { action, referenceId = reference, customers = new[] { new { customerUserId = customer.User, revision } } };
            var added = await Send(client, admin, platform + "/assignments", HttpMethod.Post, Assign("AddGroup", groupId, 0), HttpStatusCode.OK);
            Assert.Equal(1, added.GetProperty("changedCount").GetInt32());
            // A repeated identical add is a no-op with the same authoritative revision, never a duplicate period.
            var again = await Send(client, admin, platform + "/assignments", HttpMethod.Post, Assign("AddGroup", groupId, 1), HttpStatusCode.OK);
            Assert.Equal(0, again.GetProperty("changedCount").GetInt32());
            // A stale customer revision is refused before any write.
            await Send(client, admin, platform + "/assignments", HttpMethod.Post, Assign("AddGroup", groupId, 0),
                HttpStatusCode.Conflict, "customer-audience.conflict");
            var levelAdded = await Send(client, admin, platform + "/assignments", HttpMethod.Post, Assign("SetLevel", levelOneId, 1), HttpStatusCode.OK);
            Assert.Equal(1, levelAdded.GetProperty("changedCount").GetInt32());
            // Replacing the level closes the first period and starts the second in the same scope.
            var levelSwapped = await Send(client, admin, platform + "/assignments", HttpMethod.Post, Assign("SetLevel", levelTwoId, 2), HttpStatusCode.OK);
            Assert.Equal(1, levelSwapped.GetProperty("changedCount").GetInt32());
            var history = await Send(client, admin, platform + $"/assignments/{customer.User:D}?currentOnly=false&page=1&pageSize=20",
                HttpMethod.Get, null, HttpStatusCode.OK);
            Assert.Equal(3, history.GetProperty("totalCount").GetInt32());
            Assert.Equal(3L, history.GetProperty("revision").GetInt64());
            var periods = history.GetProperty("rows").EnumerateArray().ToArray();
            // A null end is omitted by the serializer; an absent "to" therefore means still current.
            static bool IsClosed(JsonElement row) => row.TryGetProperty("to", out var to) && to.ValueKind == JsonValueKind.String;
            static bool IsCurrent(JsonElement row) => !IsClosed(row);
            // Level and group kinds each keep exactly one current period; the replaced level is closed, never deleted.
            Assert.Equal(2, periods.Count(IsCurrent));
            Assert.Single(periods.Where(x => x.GetProperty("referenceId").GetGuid() == levelOneId && IsClosed(x)));
            Assert.Single(periods.Where(x => x.GetProperty("referenceId").GetGuid() == levelTwoId && IsCurrent(x)));
            Assert.Single(periods.Where(x => x.GetProperty("referenceId").GetGuid() == groupId && IsCurrent(x)));
            var currentOnly = await Send(client, admin, platform + $"/assignments/{customer.User:D}", HttpMethod.Get, null, HttpStatusCode.OK);
            Assert.Equal(2, currentOnly.GetProperty("totalCount").GetInt32());

            // 5. Retire with the expected revision; the second retire and the stale retire fail closed.
            var retired = await Send(client, admin, platform + $"/references/CustomerGroup/{groupId:D}/retire", HttpMethod.Post,
                new { expectedRevision = 2L }, HttpStatusCode.OK);
            Assert.False(retired.GetProperty("isActive").GetBoolean());
            Assert.Equal(3L, retired.GetProperty("revision").GetInt64());
            await Send(client, admin, platform + $"/references/CustomerGroup/{groupId:D}/retire", HttpMethod.Post,
                new { expectedRevision = 2L }, HttpStatusCode.Conflict, "customer-audience.conflict");
            await Send(client, admin, platform + $"/references/CustomerGroup/{groupId:D}/retire", HttpMethod.Post,
                new { expectedRevision = 3L }, HttpStatusCode.Conflict, "customer-audience.retired");
            // The default active list no longer carries it; an independent resolve still reports it inactive.
            var activeAfterRetire = await Send(client, admin, platform + "/references/CustomerGroup?search=" + tag + "G1", HttpMethod.Get, null, HttpStatusCode.OK);
            Assert.Equal(0, activeAfterRetire.GetProperty("totalCount").GetInt32());
            var retiredResolve = await Send(client, admin, platform + "/references/CustomerGroup/resolve", HttpMethod.Post,
                new { ids = new[] { groupId } }, HttpStatusCode.OK);
            Assert.False(Assert.Single(retiredResolve.EnumerateArray()).GetProperty("isActive").GetBoolean());
            // Assigning INTO a retired target is refused; it never silently reappears active.
            await Send(client, admin, platform + "/assignments", HttpMethod.Post, Assign("AddGroup", groupId, 3),
                HttpStatusCode.Conflict, "customer-audience.retired");

            // 6. Reactivate with the expected revision; stale and already-active attempts are conflicts.
            var reactivated = await Send(client, admin, platform + $"/references/CustomerGroup/{groupId:D}/reactivate", HttpMethod.Post,
                new { expectedRevision = 3L }, HttpStatusCode.OK);
            Assert.True(reactivated.GetProperty("isActive").GetBoolean());
            Assert.Equal(4L, reactivated.GetProperty("revision").GetInt64());
            await Send(client, admin, platform + $"/references/CustomerGroup/{groupId:D}/reactivate", HttpMethod.Post,
                new { expectedRevision = 3L }, HttpStatusCode.Conflict, "customer-audience.conflict");
            await Send(client, admin, platform + $"/references/CustomerGroup/{groupId:D}/reactivate", HttpMethod.Post,
                new { expectedRevision = 4L }, HttpStatusCode.Conflict, "customer-audience.conflict");
            // Retirement is non-destructive: the membership period stayed open, so re-adding is an idempotent no-op.
            var readded = await Send(client, admin, platform + "/assignments", HttpMethod.Post, Assign("AddGroup", groupId, 3), HttpStatusCode.OK);
            Assert.Equal(0, readded.GetProperty("changedCount").GetInt32());
            // Members reread exposes exactly the admitted customer with its authoritative revision.
            var members = await Send(client, admin, platform + $"/references/CustomerGroup/{groupId:D}/members?page=1&pageSize=20",
                HttpMethod.Get, null, HttpStatusCode.OK);
            Assert.Equal(1, members.GetProperty("totalCount").GetInt32());
            var memberRow = Assert.Single(members.GetProperty("rows").EnumerateArray());
            Assert.Equal(customer.User, memberRow.GetProperty("customerUserId").GetGuid());
            Assert.Equal(3L, memberRow.GetProperty("revision").GetInt64());
            Assert.NotEmpty(cultures);
        }
        finally
        {
            var errors = new List<Exception>();
            async Task Clean(Func<Task> work) { try { await work(); } catch (Exception ex) { errors.Add(ex); } }
            await Clean(async () =>
            {
                await using var db = Db<CustomerAudienceDbContext>(connection, CustomerAudienceDbContext.Schema, x => new(x));
                await using var tx = await db.Database.BeginTransactionAsync();
                await db.Set<AudienceAssignmentPeriod>().Where(x => created.Contains(x.ReferenceId)).ExecuteDeleteAsync();
                await db.Set<AudienceCustomerState>().Where(x => customerIds.Contains(x.CustomerUserId)).ExecuteDeleteAsync();
                await db.Set<AudienceMasterLabel>().Where(x => created.Contains(x.MasterId)).ExecuteDeleteAsync();
                await db.Masters.Where(x => created.Contains(x.Id)).ExecuteDeleteAsync();
                await tx.CommitAsync();
                Assert.False(await db.Set<AudienceAssignmentPeriod>().AnyAsync(x => created.Contains(x.ReferenceId)));
                Assert.False(await db.Set<AudienceCustomerState>().AnyAsync(x => customerIds.Contains(x.CustomerUserId)));
                Assert.False(await db.Masters.AnyAsync(x => created.Contains(x.Id)));
            });
            await Clean(async () =>
            {
                await using var db = Db<AccessControlDbContext>(connection, AccessControlDbContext.Schema, x => new(x));
                await using var tx = await db.Database.BeginTransactionAsync();
                await db.Assignments.Where(x => roleIds.Contains(x.RoleId)).ExecuteDeleteAsync();
                await db.RolePermissions.Where(x => roleIds.Contains(x.RoleId)).ExecuteDeleteAsync();
                await db.Roles.Where(x => roleIds.Contains(x.Id)).ExecuteDeleteAsync();
                await tx.CommitAsync();
                Assert.False(await db.Roles.AnyAsync(x => roleIds.Contains(x.Id)));
            });
            await Clean(async () =>
            {
                await using var db = Db<OrderDbContext>(connection, OrderDbContext.Schema, x => new(x));
                await db.Checkouts.Where(x => checkoutIds.Contains(x.CheckoutId)).ExecuteDeleteAsync();
                Assert.False(await db.Checkouts.AnyAsync(x => checkoutIds.Contains(x.CheckoutId)));
            });
            await Clean(async () =>
            {
                await using var db = Db<PartyDbContext>(connection, PartyDbContext.Schema, x => new(x));
                await db.Parties.Where(x => sellerIds.Contains(x.PartyId)).ExecuteDeleteAsync();
                await db.Capabilities.Where(x => sellerIds.Contains(x.PartyId)).ExecuteDeleteAsync();
                Assert.False(await db.Parties.AnyAsync(x => sellerIds.Contains(x.PartyId)));
            });
            if (errors.Count != 0) throw new AggregateException("Fixture cleanup incomplete; journal retained.", errors);
            File.Delete(journal);
            output.WriteLine("Independent management-lifecycle fixture cleanup verified.");
        }
    }

    /// <summary>
    /// The bounded assignment-candidate directory: owner authorization, trusted scope isolation,
    /// the 20-row page and 1..20 hydration caps, and that body-supplied owner identity is ignored.
    /// </summary>
    private async Task CandidateRoutesAsync(HttpClient client, AdminCustomerSelectionScope trusted,
        IAdminCustomerSelectionSource source, Actor admin, string? sellerPath,
        string platform, Guid sellerId, string tag, Customer[] customers, Customer foreign, Customer foreignMarket,
        Func<string, bool, Task> setGrant)
    {
        var ids = customers.Select(x => x.User).ToHashSet();
        var ordered = ids.OrderBy(x => x).ToArray();
        object Query(int pageSize = 20, string? search = null) => new { query = new { page = 1, pageSize, search = search ?? tag + "A",
            sort = Array.Empty<object>(), filters = Array.Empty<object>() } };
        object Hydrate(IEnumerable<Guid> body) => new { customerUserIds = body.ToArray() };

        var page = await Send(client, admin, platform + "/assignment-candidates/query", HttpMethod.Post, Query(), HttpStatusCode.OK);
        Assert.Equal(ids.Count, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(20, page.GetProperty("items").GetArrayLength());
        var firstIds = page.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("customerUserId").GetGuid()).ToArray();
        Assert.True(ids.IsSupersetOf(firstIds));
        Assert.All(page.GetProperty("items").EnumerateArray(), x => Assert.False(string.IsNullOrWhiteSpace(x.GetProperty("displayName").GetString())));

        // Independent Order reference over the same trusted scope: the candidate total must agree exactly.
        Assert.Equal(await source.CountMatchingAsync(new GridQueryRequest(1, 20, tag + "A", [], []), CancellationToken.None, trusted),
            page.GetProperty("totalCount").GetInt32());

        // 20 + 1: the second page carries exactly the remainder and never repeats page one.
        var second = await Send(client, admin, platform + "/assignment-candidates/query", HttpMethod.Post,
            new { query = new { page = 2, pageSize = 20, search = tag + "A", sort = Array.Empty<object>(), filters = Array.Empty<object>() } },
            HttpStatusCode.OK);
        var secondIds = second.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("customerUserId").GetGuid()).ToArray();
        Assert.Equal(Math.Min(20, ids.Count - 20), secondIds.Length);
        Assert.Empty(firstIds.Intersect(secondIds));
        Assert.True(ids.SetEquals(firstIds.Concat(secondIds)));

        // Search is evaluated by Order over the real recipient name "<tag>A"; it narrows to the fixture population.
        Assert.Equal(ids.Count, (await Send(client, admin, platform + "/assignment-candidates/query", HttpMethod.Post,
            Query(search: (tag + "a").ToLowerInvariant()), HttpStatusCode.OK)).GetProperty("totalCount").GetInt32());
        // A nonmatching search inside the same owner is an empty page, never the unfiltered population.
        Assert.Equal(0, (await Send(client, admin, platform + "/assignment-candidates/query", HttpMethod.Post,
            Query(search: Guid.NewGuid().ToString("N")), HttpStatusCode.OK)).GetProperty("totalCount").GetInt32());

        // Hydration resolves display data only for the exact visible identities, in ascending identity order.
        var hydrated = await Send(client, admin, platform + "/assignment-candidates/hydrate", HttpMethod.Post,
            Hydrate(firstIds), HttpStatusCode.OK);
        var rows = hydrated.EnumerateArray().ToArray();
        Assert.Equal(20, rows.Length);
        Assert.True(firstIds.ToHashSet().SetEquals(rows.Select(x => x.GetProperty("customerUserId").GetGuid())));
        Assert.All(rows, x => Assert.False(string.IsNullOrWhiteSpace(x.GetProperty("displayName").GetString())));
        Assert.Equal(rows.Select(x => x.GetProperty("customerUserId").GetGuid()).OrderBy(x => x),
            rows.Select(x => x.GetProperty("customerUserId").GetGuid()));
        // Hydration accepts 1..20 identities only; an empty batch is rejected rather than silently succeeded.
        await Send(client, admin, platform + "/assignment-candidates/hydrate", HttpMethod.Post,
            Hydrate([]), HttpStatusCode.BadRequest, "customer-audience.invalid");

        // Market isolation: the same seller's customer in the other market is never a candidate or hydrated.
        Assert.Equal(0, (await Send(client, admin, platform + "/assignment-candidates/hydrate", HttpMethod.Post,
            Hydrate([foreignMarket.User]), HttpStatusCode.OK)).GetArrayLength());
        Assert.Equal(0, (await Send(client, admin, platform + "/assignment-candidates/query", HttpMethod.Post,
            Query(search: foreignMarket.User.ToString("N")), HttpStatusCode.OK)).GetProperty("totalCount").GetInt32());
        // The platform owner is tenant-wide within the authorised market, so another seller's customer in the
        // same market IS a candidate there — identical to the S08-A bulk engine's platform scope.
        var platformForeign = await Send(client, admin, platform + "/assignment-candidates/hydrate", HttpMethod.Post,
            Hydrate([foreign.User]), HttpStatusCode.OK);
        Assert.Equal(foreign.User, Assert.Single(platformForeign.EnumerateArray()).GetProperty("customerUserId").GetGuid());

        // Body-supplied owner identity is never consulted; scope comes only from the authorised route.
        var spoofed = await Send(client, admin, platform + "/assignment-candidates/query", HttpMethod.Post,
            new { query = new { page = 1, pageSize = 20, search = tag + "A", sort = Array.Empty<object>(), filters = Array.Empty<object>() },
                sellerPartyId = Guid.NewGuid(), market = "ZZ", actor = Guid.NewGuid() }, HttpStatusCode.OK);
        Assert.Equal(ids.Count, spoofed.GetProperty("totalCount").GetInt32());

        // Both bounds are enforced by Order's trusted contract; the route fails closed as invalid, never widens.
        await Send(client, admin, platform + "/assignment-candidates/query", HttpMethod.Post, Query(pageSize: 0),
            HttpStatusCode.BadRequest, "customer-audience.invalid");
        await Send(client, admin, platform + "/assignment-candidates/query", HttpMethod.Post, Query(pageSize: 21),
            HttpStatusCode.BadRequest, "customer-audience.invalid");
        await Send(client, admin, platform + "/assignment-candidates/hydrate", HttpMethod.Post,
            new { customerUserIds = Enumerable.Range(0, 21).Select(_ => Guid.NewGuid()).ToArray() },
            HttpStatusCode.BadRequest, "customer-audience.invalid");
        await Send(client, admin, platform + "/assignment-candidates/hydrate", HttpMethod.Post,
            new { customerUserIds = new[] { ordered[0], ordered[0] } }, HttpStatusCode.BadRequest, "customer-audience.invalid");
        await Send(client, admin, platform + "/assignment-candidates/hydrate", HttpMethod.Post,
            new { customerUserIds = new[] { Guid.Empty } }, HttpStatusCode.BadRequest, "customer-audience.invalid");

        // Authorization: the candidate read needs order.view beside customer-audience view on the same owner.
        await setGrant("order.view", false);
        await Send(client, admin, platform + "/assignment-candidates/query", HttpMethod.Post, Query(),
            HttpStatusCode.Forbidden, "admin.authorization.denied");
        await Send(client, admin, platform + "/assignment-candidates/hydrate", HttpMethod.Post,
            Hydrate(ordered.Take(1)), HttpStatusCode.Forbidden, "admin.authorization.denied");
        await setGrant("order.view", true);
        // The other half of ReadAssignments denies identically when revoked.
        await setGrant("customeraudience.view", false);
        await Send(client, admin, platform + "/assignment-candidates/query", HttpMethod.Post,
            Query(), HttpStatusCode.Forbidden, "admin.authorization.denied");
        await setGrant("customeraudience.view", true);

        if (sellerPath is not null)
        {
            var adminSeller = platform + "/seller/" + sellerId.ToString("D");
            var sellerTrusted = new AdminCustomerSelectionScope(sellerId, trusted.Market);
            var sellerPage = await Send(client, admin, adminSeller + "/assignment-candidates/query", HttpMethod.Post, Query(), HttpStatusCode.OK);
            Assert.Equal(await source.CountMatchingAsync(new GridQueryRequest(1, 20, tag + "A", [], []),
                CancellationToken.None, sellerTrusted), sellerPage.GetProperty("totalCount").GetInt32());
            Assert.Equal(1, (await Send(client, admin, adminSeller + "/assignment-candidates/hydrate", HttpMethod.Post,
                Hydrate(ordered.Take(1)), HttpStatusCode.OK)).GetArrayLength());
            Assert.Equal(0, (await Send(client, admin, adminSeller + "/assignment-candidates/hydrate", HttpMethod.Post,
                Hydrate([foreignMarket.User]), HttpStatusCode.OK)).GetArrayLength());
            // Seller isolation: the seller-owned route never reaches another seller's customer in the same market.
            Assert.Equal(0, (await Send(client, admin, adminSeller + "/assignment-candidates/hydrate", HttpMethod.Post,
                Hydrate([foreign.User]), HttpStatusCode.OK)).GetArrayLength());
            // An unknown seller identity is not disclosed: the candidate read fails closed as missing.
            await Send(client, admin, platform + "/seller/" + Guid.NewGuid().ToString("D") + "/assignment-candidates/hydrate",
                HttpMethod.Post, Hydrate(ordered.Take(1)), HttpStatusCode.NotFound, "customer-audience.missing");
        }
    }

    private async Task BulkAsync(HttpClient client, Actor actor, string path, Guid group, string search, int count, string action = "AddGroup")
    {
        var filter = Filter(search);
        var preview = await Send(client, actor, path + "/assignments/bulk/preview", HttpMethod.Post,
            new { action, referenceId = group, filter }, HttpStatusCode.OK);
        Assert.Equal(count, preview.GetProperty("matchedCount").GetInt32());
        var selection = new { operationId = Guid.NewGuid(), action, referenceId = group, preview };
        var prepared = await Send(client, actor, path + "/assignments/bulk/prepare", HttpMethod.Post, new { selection, filter }, HttpStatusCode.OK);
        var preparedReplay = await Send(client, actor, path + "/assignments/bulk/prepare", HttpMethod.Post, new { selection, filter }, HttpStatusCode.OK);
        Assert.Equal(prepared.GetRawText(), preparedReplay.GetRawText());
        var commit = await Send(client, actor, path + "/assignments/bulk/commit", HttpMethod.Post,
            new { selection, expectedRevision = 1L, filter }, HttpStatusCode.OK);
        Assert.Equal(count, commit.GetProperty("changedCount").GetInt32());
        var replay = await Send(client, actor, path + "/assignments/bulk/commit", HttpMethod.Post,
            new { selection, expectedRevision = 1L, filter }, HttpStatusCode.OK);
        Assert.Equal(commit.GetRawText(), replay.GetRawText());
        var nextPreview = await Send(client, actor, path + "/assignments/bulk/preview", HttpMethod.Post,
            new { action, referenceId = group, filter }, HttpStatusCode.OK);
        var cancel = new { operationId = Guid.NewGuid(), action, referenceId = group, preview = nextPreview };
        await Send(client, actor, path + "/assignments/bulk/prepare", HttpMethod.Post, new { selection = cancel, filter }, HttpStatusCode.OK);
        var cancelled = await Send(client, actor, path + "/assignments/bulk/cancel", HttpMethod.Post,
            new { selection = cancel, expectedRevision = 1L }, HttpStatusCode.OK);
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString(), ignoreCase: true);
    }

    private async Task MembersAsync(HttpClient client, Actor actor, string path, Guid group, string search, HashSet<Guid> expected, string kind = "CustomerGroup", long revision = 1)
    {
        var actual = new HashSet<Guid>();
        for (var page = 1; page <= (expected.Count + 19) / 20; page++)
        {
            var body = await Send(client, actor, MemberPath(path, group, kind) + $"?page={page}&pageSize=20&search={Uri.EscapeDataString(search)}",
                HttpMethod.Get, null, HttpStatusCode.OK);
            Assert.Equal(expected.Count, body.GetProperty("totalCount").GetInt32());
            Assert.Equal(1L, body.GetProperty("referenceRevision").GetInt64());
            var rows = body.GetProperty("rows").EnumerateArray().ToArray();
            Assert.Equal(Math.Min(20, expected.Count - (page - 1) * 20), rows.Length);
            foreach (var row in rows) { Assert.True(actual.Add(row.GetProperty("customerUserId").GetGuid())); Assert.Equal(revision, row.GetProperty("revision").GetInt64()); }
        }
        Assert.True(expected.SetEquals(actual));
        var none = await Send(client, actor, MemberPath(path, group, kind) + "?search=" + Guid.NewGuid().ToString("N"), HttpMethod.Get, null, HttpStatusCode.OK);
        Assert.Equal(0, none.GetProperty("totalCount").GetInt32());
        Assert.Empty(none.GetProperty("rows").EnumerateArray());
    }

    private async Task<JsonElement> Send(HttpClient client, Actor actor, string path, HttpMethod method, object? body,
        HttpStatusCode expected, string? error = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Host = "alpha.localhost";
        request.Headers.Add("X-Tooba-Dev-Actor-User-Id", actor.User.ToString("D"));
        if (actor.Seller is { } seller) request.Headers.Add("X-Tooba-Seller-Party-Id", seller.ToString("D"));
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        output.WriteLine($"{method} {path.Split('?')[0]}: {(int)response.StatusCode}");
        Assert.True(expected == response.StatusCode,
            $"Expected {(int)expected}, received {(int)response.StatusCode} for {method} {path.Split('?')[0]}: {raw}");
        using var parsed = JsonDocument.Parse(raw);
        if (error is not null) Assert.Equal(error, parsed.RootElement.GetProperty("errorCode").GetString());
        return parsed.RootElement.Clone();
    }

    private static string MemberPath(string path, Guid group, string kind = "CustomerGroup") => path + $"/references/{kind}/{group:D}/members";
    private static object Filter(string search) => new { page = 1, pageSize = 20, search, sort = Array.Empty<object>(), filters = Array.Empty<object>() };
    private sealed record Actor(Guid User, Guid Role, Guid? Seller);
    private sealed record Customer(Guid User, Guid Checkout, Guid Order, Guid Seller, string Market, string Name);
    private static Customer NewCustomer(Guid seller, string market, string name) => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), seller, market, name);

    private static CheckoutGroup MakeCheckout(Customer customer, DateTimeOffset now)
    {
        var line = OrderLine.FromCheckout(customer.Order, Guid.NewGuid(), Guid.NewGuid(), customer.Seller,
            1m, 1000m, "IRR", true, Guid.NewGuid(), null, "Taxable", 0m, 0m, 1000m, null,
            unitCodeSnapshot: "kg", quantityDecimalPlacesSnapshot: 2);
        var order = SellerOrder.Open(customer.Checkout, customer.Seller, ("S08-" + customer.Order.ToString("N"))[..20],
            OrderMode.OnlinePurchase, "IRR", [line]);
        order.Cancel();
        var checkout = CheckoutGroup.Submit(customer.Checkout, "s08-" + customer.Checkout.ToString("N"), Guid.NewGuid(),
            OrderMode.OnlinePurchase, null, customer.User, customer.Market, "IRR", SalesChannel.Marketplace, [order], now,
            recipientName: customer.Name);
        checkout.ClearDomainEvents();
        return checkout;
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
        cs.Pooling = false; cs.ApplicationName = "tooba-s08-private-http-fixture";
        await using var connection = new NpgsqlConnection(cs.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT current_database(), current_setting('transaction_read_only'), system_identifier::text FROM pg_control_system()", connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(database, reader.GetString(0)); Assert.Equal("off", reader.GetString(1));
        Assert.Equal(Env("TOOBA_S06_AUTH_PG_SYSTEM_ID"), reader.GetString(2));
        return cs.ConnectionString;
    }

    private static Task Write(IAuthorizationTupleWriter engine, Guid actor, string type, string id, string relation,
        AuthorizationRelationshipOperation operation = AuthorizationRelationshipOperation.Touch) =>
        engine.WriteAsync(new AuthorizationRelationshipWrite { Subject = AuthorizationSubject.ForUser(actor),
            Resource = new AuthorizationResource { Type = type, Id = id }, Relation = relation, Operation = operation }, CancellationToken.None);

    private sealed class PrivateFactory(bool marketplace, string connection, string market) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(Environments.Development);
            builder.ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Tooba:Edition"] = marketplace ? "Marketplace" : "SingleStore",
                ["Tooba:DeploymentId"] = "s08-private-http",
                ["Tooba:Marketplace:ConnectionReference"] = "marketplace",
                ["Tooba:SingleStore:Tenants:0:TenantId"] = "store-alpha",
                ["Tooba:SingleStore:Tenants:0:Status"] = "Active",
                ["Tooba:SingleStore:Tenants:0:ConnectionReference"] = "tenant-alpha",
                ["Tooba:SingleStore:Tenants:0:Hosts:0"] = "alpha.localhost",
                ["Tooba:PostgreSQL:ConnectionReferences:" + (marketplace ? "marketplace" : "tenant-alpha")] = connection,
                ["Tooba:StoreCommerce:Market"] = market, ["Tooba:StoreCommerce:AllowedMarkets:0"] = market,
                ["Tooba:StoreCommerce:DefaultCurrency"] = "IRR",
                ["Tooba:StoreCommerce:SalesChannel"] = "Marketplace",
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:Market"] = market,
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:AllowedMarkets:0"] = market,
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:DefaultCurrency"] = "IRR",
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:SalesChannel"] = "Marketplace",
                ["Tooba:Authorization:Mode"] = "InMemory",
                ["Tooba:Authorization:ApplySchemaOnStartup"] = "false",
                ["Tooba:Outbox:Enabled"] = "false", ["Tooba:Messaging:Enabled"] = "false",
                ["Tooba:CartExpiry:Enabled"] = "false", ["Tooba:PaymentReconciliation:Enabled"] = "false",
                ["CustomerAudience:Bulk:LifetimeSeconds"] = "3600",
                ["CustomerAudience:Bulk:Maintenance:Enabled"] = "false", ["Payment:Mode"] = "Sandbox"
            }));
            builder.ConfigureTestServices(services =>
            {
                foreach (var registration in services.Where(d => d.ServiceType == typeof(IHostedService)
                    && d.ImplementationType?.FullName != "Microsoft.AspNetCore.Hosting.GenericWebHostService").ToArray())
                    services.Remove(registration);
                services.RemoveAll<IAuthorizationService>();
                services.RemoveAll<IAuthorizationTupleWriter>();
                services.AddSingleton(sp => new AuthorizationSwitch(sp.GetRequiredService<InMemoryAuthorizationAdapter>(),
                    sp.GetRequiredService<FailClosedAuthorizationAdapter>()));
                services.AddSingleton<IAuthorizationService>(sp => sp.GetRequiredService<AuthorizationSwitch>());
                services.AddSingleton<IAuthorizationTupleWriter>(sp => sp.GetRequiredService<AuthorizationSwitch>());
            });
        }
    }

    private sealed class AuthorizationSwitch(InMemoryAuthorizationAdapter healthy, FailClosedAuthorizationAdapter unavailable) :
        IAuthorizationService, IAuthorizationTupleWriter
    {
        public volatile bool Fault;
        public Task<AuthorizationDecision> CanAsync(AuthorizationCheck check, CancellationToken token) =>
            Fault && check.Resource.Type == AuthorizationObjectTypes.Permission && check.Resource.Id == "customeraudience.view"
                ? unavailable.CanAsync(check, token) : healthy.CanAsync(check, token);
        public Task WriteAsync(AuthorizationRelationshipWrite write, CancellationToken token) => healthy.WriteAsync(write, token);
    }
}
