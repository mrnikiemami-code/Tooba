using System.Reflection;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.DependencyInjection;
using Tooba.BuildingBlocks.Presentation;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.BuildingBlocks.Security;
using Tooba.BuildingBlocks.Grid;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Endpoints;
using Tooba.Promotion.Endpoints.Authoring;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignCustomerAccessTests
{
    [Fact]
    public async Task Commercial_campaign_routes_dispatch_actual_draft_identity_with_exact_owner_and_fresh_grants()
    {
        var h = new Harness();
        var store = DispatchProxy.Create<IPromotionCampaignDraftStore, RecordingCommercialCampaignStore>();
        var recording = (RecordingCommercialCampaignStore)(object)store;
        recording.CampaignId = h.Campaign;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.Logging.ClearProviders();
        builder.Services.AddRouting();
        builder.Services.AddToobaObservabilityFoundation();
        builder.Services.AddPromotionEndpointPresentation();
        builder.Services.AddToobaCqrsFoundation(typeof(CreatePromotionCampaignDraftCommand).Assembly);
        builder.Services.AddProblemDetails();
        builder.Services.AddSingleton<IExceptionPresentationService, ExceptionPresentationService>();
        builder.Services.AddSingleton<IAdminPanelAccess>(h.Admin);
        builder.Services.AddSingleton<ISellerPanelAccess>(h.Seller);
        builder.Services.AddSingleton<IPlatformEffectiveAccessReader>(h.Grants);
        builder.Services.AddSingleton<IAuthorizationService>(h.Authorization);
        builder.Services.AddSingleton<ICurrentEdition>(h.Edition);
        builder.Services.AddSingleton<ICurrentTenant>(h.Tenant);
        builder.Services.AddSingleton<ICurrentStoreCommerceContext>(h.Commerce);
        builder.Services.AddSingleton(store);
        var grid = new RecordingCampaignGridReader();
        builder.Services.AddSingleton<IPromotionCampaignGridReader>(grid);
        await using var app = builder.Build();
        CommercialCampaignEndpoints.Map(app);
        var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(x => x.Endpoints).OfType<RouteEndpoint>().ToArray();
        Assert.Equal(31, routes.Length);
        Assert.Equal(13, routes.Count(r =>
            r.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()?.Owner == CampaignCustomerRouteOwner.Platform));
        Assert.Equal(12, routes.Count(r =>
            r.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()?.Owner == CampaignCustomerRouteOwner.AdminSeller));
        Assert.Equal(6, routes.Count(r =>
            r.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()?.Owner == CampaignCustomerRouteOwner.Seller));
        RouteEndpoint Find(CampaignCustomerRouteOwner owner, string method, bool item) => routes.Single(r =>
        {
            var expected = item
                ? owner == CampaignCustomerRouteOwner.AdminSeller
                    ? "v1/admin/promotion-campaigns/{campaignId:guid}/seller/{sellerPartyId:guid}"
                    : owner == CampaignCustomerRouteOwner.Seller
                        ? "v1/seller/promotion-campaigns/{campaignId:guid}"
                        : "v1/admin/promotion-campaigns/{campaignId:guid}"
                : owner == CampaignCustomerRouteOwner.AdminSeller
                    ? "v1/admin/promotion-campaigns/seller/{sellerPartyId:guid}"
                    : owner == CampaignCustomerRouteOwner.Seller
                        ? "v1/seller/promotion-campaigns"
                        : "v1/admin/promotion-campaigns";
            return r.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()?.Owner == owner
                && r.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains(method)
                && r.RoutePattern.RawText!.Trim('/') == expected;
        });
        using var scope = app.Services.CreateScope();
        foreach (var request in new[] { typeof(CreatePromotionCampaignDraftCommand), typeof(GetPromotionCampaignDraftQuery), typeof(ListPromotionCampaignDraftsQuery), typeof(QueryPromotionCampaignGrid) })
            Assert.Single(scope.ServiceProvider.GetServices(typeof(IValidator<>).MakeGenericType(request)));

        var body = new CreateCommercialCampaignBody("  Real draft  ", DateTimeOffset.UnixEpoch.AddDays(1), null, h.Campaign);
        Assert.Equal(201, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Platform, "POST", false), h.Campaign, body));
        Assert.Null(recording.Owner);
        Assert.Equal("Real draft", recording.Name);
        Assert.Equal(h.Campaign, recording.CreationId);
        var createCalls = recording.Calls;
        Assert.Equal(400, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Platform, "POST", false), h.Campaign, body with { CreationId = Guid.Empty }));
        Assert.Equal(createCalls, recording.Calls);
        Assert.Equal(200, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Platform, "GET", true), h.Campaign, null));
        Assert.Equal(200, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Platform, "GET", false), h.Campaign, null));
        Assert.Null(recording.ListOwner);
        Assert.Equal(20, recording.PageSize);

        Assert.Equal(201, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Seller, "POST", false), h.Campaign, body));
        Assert.Equal(h.Seller.Seller, recording.Owner);
        Assert.Equal(200, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Seller, "GET", true), h.Campaign, null));
        Assert.Equal(h.Seller.Seller, recording.LastReadScope!.CallerSellerId);
        Assert.Equal(200, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.AdminSeller, "GET", true), h.Campaign, null, h.Seller.Seller));
        Assert.Equal(404, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Platform, "GET", true), h.Campaign, null));
        Assert.Equal(404, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.AdminSeller, "GET", true), h.Campaign, null, Guid.NewGuid()));
        Assert.Equal(200, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.AdminSeller, "GET", false), h.Campaign, null, h.Seller.Seller));
        Assert.Equal(h.Seller.Seller, recording.ListOwner);

        var calls = recording.Calls;
        h.Grants.Values = [Global("promotion.view"), Global("order.view")];
        Assert.Equal(403, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Platform, "POST", false), h.Campaign, body));
        Assert.Equal(calls, recording.Calls);
        h.Grants.Values = [Global("promotion.view"), Global("order.view"), Global("promotion.manage")];
        Assert.Equal(400, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Platform, "POST", false), h.Campaign, body with { Name = "" }));
        Assert.Equal(calls, recording.Calls);
        h.Authorization.Decision = AuthorizationDecision.Unavailable("controlled-test");
        Assert.Equal(503, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Platform, "GET", false), h.Campaign, null));
        Assert.Equal(calls, recording.Calls);

        h.Authorization.Decision = AuthorizationDecision.Allow();
        Assert.Equal(200, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Platform, "GET", false), h.Campaign,
            null, query: "?page=2&ownerScope=seller"));
        Assert.True(recording.SellerOwnedListCalled);
        Assert.Equal(2, recording.Page);
        Assert.Equal(20, recording.PageSize);
        calls = recording.Calls;
        Assert.Equal(404, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.AdminSeller, "GET", false), h.Campaign,
            null, h.Seller.Seller, "?ownerScope=seller"));
        Assert.Equal(404, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Seller, "GET", false), h.Campaign,
            null, query: "?ownerScope=seller"));
        Assert.Equal(400, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Platform, "GET", false), h.Campaign,
            null, query: "?ownerScope=platform"));
        Assert.Equal(400, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Platform, "GET", false), h.Campaign,
            null, query: "?ownerScope="));
        Assert.Equal(calls, recording.Calls);
        RouteEndpoint GridRoute(CampaignCustomerRouteOwner owner) => routes.Single(r =>
            r.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()?.Owner == owner
            && r.RoutePattern.RawText!.EndsWith("/query", StringComparison.Ordinal));
        var gridBody = new CampaignGridBody(new GridQueryRequest(2, 20, " real ", [],
            [new GridFilterRequest("status", "equals", "draft", null, null)]), "fa-IR");
        Assert.Equal(200, await InvokeAsync(app, GridRoute(CampaignCustomerRouteOwner.Platform), h.Campaign,
            gridBody, query: "?ownerScope=seller"));
        Assert.True(grid.SellerOwned);
        Assert.Null(grid.Owner);
        Assert.Equal("real", grid.Query!.Search);
        Assert.Equal(2, grid.Query.Page);
        Assert.Equal(200, await InvokeAsync(app, GridRoute(CampaignCustomerRouteOwner.AdminSeller), h.Campaign,
            gridBody, h.Seller.Seller));
        Assert.Equal(h.Seller.Seller, grid.Owner);
        Assert.False(grid.SellerOwned);
        var gridCalls = grid.Calls;
        Assert.Equal(404, await InvokeAsync(app, GridRoute(CampaignCustomerRouteOwner.AdminSeller), h.Campaign,
            gridBody, h.Seller.Seller, "?ownerScope=seller"));
        Assert.Equal(400, await InvokeAsync(app, GridRoute(CampaignCustomerRouteOwner.Platform), h.Campaign,
            gridBody with { Query = gridBody.Query with { Filters = [new GridFilterRequest("sellerPartyId", "equals", "x", null, null)] } }));
        Assert.Equal(gridCalls, grid.Calls);
        h.Edition.Current = new EditionContext(ToobaEdition.SingleStore, "test");
        h.Tenant.Current = new TenantContext(new TenantId("test-store"), TenantStatus.Active,
            new ConnectionReference("test-db"), "Test", null, null, "test.local", null);
        Assert.Equal(404, await InvokeAsync(app, Find(CampaignCustomerRouteOwner.Platform, "GET", false), h.Campaign,
            null, query: "?ownerScope=seller"));
        Assert.Equal(calls, recording.Calls);
        Assert.Equal(404, await InvokeAsync(app, GridRoute(CampaignCustomerRouteOwner.Platform), h.Campaign,
            gridBody, query: "?ownerScope=seller"));
        Assert.Equal(gridCalls, grid.Calls);
    }

    private sealed class RecordingCampaignGridReader : IPromotionCampaignGridReader
    {
        public Guid? Owner { get; private set; }
        public bool SellerOwned { get; private set; }
        public GridQueryRequest? Query { get; private set; }
        public int Calls { get; private set; }

        public Task<PromotionCampaignDraftPage> QueryAsync(Guid? authorizedOwnerSellerId, bool sellerOwnedOnly,
            GridQueryRequest query, string culture, CancellationToken token)
        {
            Calls++;
            Owner = authorizedOwnerSellerId;
            SellerOwned = sellerOwnedOnly;
            Query = query;
            return Task.FromResult(new PromotionCampaignDraftPage([], 0, query.Page, query.PageSize));
        }
    }

    // Controlled route persistence seam; no live DB or physical authorization outage claim.
    public class RecordingCommercialCampaignStore : DispatchProxy
    {
        public Guid CampaignId { get; set; }
        public Guid? Owner { get; private set; }
        public Guid? CreationId { get; private set; }
        public string Name { get; private set; } = "";
        public Guid? ListOwner { get; private set; }
        public bool SellerOwnedListCalled { get; private set; }
        public int Page { get; private set; }
        public int PageSize { get; private set; }
        public int Calls { get; private set; }
        public PromotionCampaignScope? LastReadScope { get; private set; }
        private DateTimeOffset _from;
        private DateTimeOffset? _to;
        private PromotionCampaignDraft View() => new(CampaignId, Owner, Name, _from, _to, 1);

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            Calls++;
            switch (method!.Name)
            {
                case nameof(IPromotionCampaignDraftStore.CreateAsync):
                    Owner = (Guid?)args![0];
                    Name = (string)args[1]!;
                    _from = (DateTimeOffset)args[2]!;
                    _to = (DateTimeOffset?)args[3];
                    CreationId = (Guid?)args[5];
                    return Task.FromResult(View());
                case nameof(IPromotionCampaignDraftStore.GetAsync):
                    LastReadScope = (PromotionCampaignScope)args![0]!;
                    if (LastReadScope.CampaignId != CampaignId || (LastReadScope.CallerSellerId.HasValue && LastReadScope.CallerSellerId != Owner))
                        return Task.FromException<PromotionCampaignDraft>(new ContractOperationException(PromotionErrorCodes.Missing));
                    return Task.FromResult(View());
                case nameof(IPromotionCampaignDraftStore.ListAsync):
                    ListOwner = (Guid?)args![0];
                    Page = (int)args[1]!;
                    PageSize = (int)args[2]!;
                    IReadOnlyList<PromotionCampaignDraft> rows = ListOwner == Owner ? [View()] : [];
                    return Task.FromResult(new PromotionCampaignDraftPage(rows, rows.Count, Page, PageSize));
                case nameof(IPromotionCampaignDraftStore.ListSellerOwnedAsync):
                    SellerOwnedListCalled = true;
                    Page = (int)args![0]!;
                    PageSize = (int)args[1]!;
                    IReadOnlyList<PromotionCampaignDraft> ownedRows = [View() with { SellerPartyId = Guid.NewGuid() }];
                    return Task.FromResult(new PromotionCampaignDraftPage(ownedRows, ownedRows.Count, Page, PageSize));
                default: throw new NotSupportedException(method.Name);
            }
        }
    }
}
