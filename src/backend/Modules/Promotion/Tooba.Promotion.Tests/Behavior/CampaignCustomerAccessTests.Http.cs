using System.Reflection;
using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.DependencyInjection;
using Tooba.BuildingBlocks.Presentation;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Endpoints;
using Tooba.Promotion.Endpoints.Authoring;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignCustomerAccessTests
{
    [Fact]
    public async Task Production_routes_use_real_MediatR_handlers_and_validators_with_fresh_authority()
    {
        var h = new Harness();
        var store = DispatchProxy.Create<ICampaignCustomerEditStore, RecordingCustomerStore>();
        var recording = (RecordingCustomerStore)(object)store;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.Logging.ClearProviders();
        builder.Services.AddRouting();
        builder.Services.AddToobaObservabilityFoundation();
        builder.Services.AddPromotionEndpointPresentation();
        builder.Services.AddToobaCqrsFoundation(typeof(ReadCampaignCustomerTargetTreeQuery).Assembly);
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

        await using var app = builder.Build();
        CampaignCustomerEndpoints.Map(app);
        var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(x => x.Endpoints).OfType<RouteEndpoint>().ToArray();
        Assert.Equal(42, routes.Length);
        Assert.All(Enum.GetValues<CampaignCustomerRouteOwner>(), owner =>
            Assert.Equal(14, routes.Count(r => r.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()?.Owner == owner)));

        using var scope = app.Services.CreateScope();
        Assert.NotEmpty(scope.ServiceProvider.GetServices<IValidator<ApplyCampaignCustomerDeltaCommand>>());
        Assert.NotEmpty(scope.ServiceProvider.GetServices<IValidator<ReadCampaignCustomerTargetTreeQuery>>());

        var platform = routes.Single(r => r.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()?.Owner
            == CampaignCustomerRouteOwner.Platform && r.RoutePattern.RawText!.EndsWith("/tree", StringComparison.Ordinal)
            && r.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains("GET"));
        var seller = routes.Single(r => r.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()?.Owner
            == CampaignCustomerRouteOwner.Seller && r.RoutePattern.RawText!.EndsWith("/tree", StringComparison.Ordinal)
            && r.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains("GET"));
        var delta = routes.Single(r => r.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()?.Owner
            == CampaignCustomerRouteOwner.Platform && r.RoutePattern.RawText!.EndsWith("/delta", StringComparison.Ordinal));

        var result = await InvokeAsync(app, platform, h.Campaign, null);
        Assert.Equal(200, result);
        Assert.Equal(1, recording.Calls);
        Assert.Equal(h.Admin.Actor, recording.Scope!.ActorUserId);
        Assert.Null(recording.Grant!.SellerPartyId);

        result = await InvokeAsync(app, seller, h.Campaign, null);
        Assert.Equal(200, result);
        Assert.Equal(2, recording.Calls);
        Assert.Equal(h.Seller.Seller, recording.Grant!.SellerPartyId);
        Assert.Equal("IR", recording.Grant.Market);

        h.Grants.Values = [Global("promotion.view"), Global("order.view")];
        result = await InvokeAsync(app, delta, h.Campaign,
            new CampaignCustomerDeltaBody(Guid.NewGuid(), 1, [Guid.NewGuid()], []));
        Assert.Equal(403, result);
        Assert.Equal(2, recording.Calls);

        h.Grants.Values = [Global("promotion.view"), Global("order.view"), Global("promotion.manage")];
        result = await InvokeAsync(app, delta, h.Campaign,
            new CampaignCustomerDeltaBody(Guid.NewGuid(), 1, Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToArray(), []));
        Assert.Equal(400, result);
        Assert.Equal(2, recording.Calls);

        result = await InvokeAsync(app, delta, h.Campaign,
            new CampaignCustomerDeltaBody(Guid.NewGuid(), 1, [Guid.NewGuid()], []));
        Assert.Equal(200, result);
        Assert.Equal(3, recording.Calls);

        h.Authorization.Decision = AuthorizationDecision.Unavailable("controlled-test");
        result = await InvokeAsync(app, platform, h.Campaign, null);
        Assert.Equal(503, result);
        Assert.Equal(3, recording.Calls);
    }

    private static async Task<int> InvokeAsync(WebApplication app, RouteEndpoint endpoint, Guid campaignId, object? body)
    {
        using var scope = app.Services.CreateScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.SetEndpoint(endpoint);
        context.Request.Method = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Single();
        context.Request.RouteValues["campaignId"] = campaignId.ToString("D");
        context.Request.RouteValues["sessionId"] = Guid.NewGuid().ToString("D");
        context.Request.Path = "/customer-targeting-test";
        context.Request.Headers.AcceptLanguage = "en";
        context.Response.Body = new MemoryStream();
        if (body is not null)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(body, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            context.Request.ContentType = "application/json";
            context.Request.ContentLength = bytes.Length;
            context.Request.Body = new MemoryStream(bytes);
            context.Features.Set<IHttpRequestBodyDetectionFeature>(new RequestBodyFeature());
        }
        app.Services.GetRequiredService<IHttpContextAccessor>().HttpContext = context;
        try
        {
            await endpoint.RequestDelegate!(context);
        }
        catch (Exception ex)
        {
            await app.Services.GetRequiredService<IExceptionPresentationService>().WriteAsync(context, ex, CancellationToken.None);
        }
        finally
        {
            app.Services.GetRequiredService<IHttpContextAccessor>().HttpContext = null;
        }
        return context.Response.StatusCode;
    }

    private sealed class RequestBodyFeature : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }

    // Controlled persistence seam: validates actual route dispatch, not database behavior or live authentication.
    public class RecordingCustomerStore : DispatchProxy
    {
        public int Calls { get; private set; }
        public CampaignCustomerEditScope? Scope { get; private set; }
        public CampaignCustomerDirectoryGrant? Grant { get; private set; }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            Calls++;
            Scope = (CampaignCustomerEditScope)args![0]!;
            Grant = (CampaignCustomerDirectoryGrant)args[1]!;
            return method!.Name switch
            {
                nameof(ICampaignCustomerEditStore.ReadTreeAsync) =>
                    Task.FromResult(new CampaignCustomerTreeReceipt(null, 7)),
                nameof(ICampaignCustomerEditStore.ApplyDeltaAsync) =>
                    Task.FromResult(new CampaignCustomerDeltaReceipt(new CampaignCustomerEditSnapshot(
                        (Guid)args[2]!, Guid.NewGuid(), Guid.NewGuid(), "include", 7, 0, 2, 1,
                        "editing", DateTimeOffset.UtcNow.AddHours(2), null, null), 1, 0)),
                _ => throw new NotSupportedException(method.Name)
            };
        }
    }
}
