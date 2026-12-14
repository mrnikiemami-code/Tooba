#pragma warning disable CS1591
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Endpoints.Admin;
using Tooba.Promotion.Endpoints.Seller;

namespace Tooba.Promotion.Endpoints.Authoring;

internal sealed record BenefitOfferSelectionRouteAuthority(bool Admin, bool SellerFromRoute);

/// <summary>Thin module-owned HTTP boundary for server-side SetPrice offer selection sessions and sets.</summary>
public static class BenefitOfferSelectionEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        MapRoutes(app.MapGroup("/v1/admin/promotion-benefit-offer-selections")
            .WithMetadata(new BenefitOfferSelectionRouteAuthority(true, false)));
        MapRoutes(app.MapGroup("/v1/admin/promotion-benefit-offer-selections/seller/{sellerPartyId:guid}")
            .WithMetadata(new BenefitOfferSelectionRouteAuthority(true, true)));
        MapRoutes(app.MapGroup("/v1/seller/promotion-benefit-offer-selections")
            .WithMetadata(new BenefitOfferSelectionRouteAuthority(false, false)));
    }

    private static void MapRoutes(RouteGroupBuilder group)
    {
        group.MapPost("/edit-sessions", Begin);
        var sessions = group.MapGroup("/edit-sessions/{sessionId:guid}");
        sessions.MapGet("", GetSession);
        sessions.MapPost("/candidates/query", Candidates);
        sessions.MapPost("/selected/query", Selected);
        sessions.MapPost("/probe", Probe);
        sessions.MapPost("/matching/preview", Preview);
        sessions.MapPost("/delta", Delta);
        sessions.MapPost("/select-all", SelectAll);
        sessions.MapPost("/clear", Clear);
        sessions.MapPost("/confirm", Confirm);
        sessions.MapPost("/cancel", Cancel);
        group.MapGet("/sets/{selectionSetId:guid}", GetSet);
        group.MapPost("/sets/{selectionSetId:guid}/revalidate", Revalidate);
        group.MapPost("/sets/{selectionSetId:guid}/remove-invalid", RemoveInvalid);
    }

    private static async Task<BenefitOfferSelectionScope> ScopeAsync(HttpContext http, CancellationToken token)
    {
        var authority = http.GetEndpoint()?.Metadata.GetMetadata<BenefitOfferSelectionRouteAuthority>()
            ?? throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        if (!authority.Admin)
        {
            var sellerId = await http.RequestServices.GetRequiredService<IPromotionSellerAuthorizer>().RequireSellerPartyIdAsync(http, token);
            if (sellerId == Guid.Empty) throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
            return new(sellerId);
        }
        await http.RequestServices.GetRequiredService<IPromotionAdminAuthorizer>().RequireAuthorizedAsync(http, token);
        if (!authority.SellerFromRoute) return new((Guid?)null);
        if (!Guid.TryParse(Convert.ToString(http.Request.RouteValues["sellerPartyId"]), out var requested) || requested == Guid.Empty)
            throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        return new(requested);
    }

    private static BenefitOfferSelectionQuery ToQuery(BenefitOfferQueryBody body) =>
        new(body.Page, body.PageSize, body.SearchTerms ?? [], body.PriceMin, body.PriceMax);

    private static async Task<IResult> Begin(HttpContext http, BeginBenefitOfferSelectionBody body, IBenefitOfferSelectionStore store,
        ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.BeginSessionAsync(scope, body.RequestId,
            body.SelectionSetId, body.ExpectedSetRevision, body.Currency ?? string.Empty, body.SpecialPriceMinor, ct)));
    }

    private static async Task<IResult> GetSession(Guid sessionId, HttpContext http, IBenefitOfferSelectionStore store,
        ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.GetSessionAsync(scope, sessionId, ct)));
    }

    private static async Task<IResult> GetSet(Guid selectionSetId, HttpContext http, IBenefitOfferSelectionStore store,
        ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.GetSetAsync(scope, selectionSetId, ct)));
    }

    private static async Task<IResult> Candidates(Guid sessionId, BenefitOfferQueryEnvelope body, HttpContext http,
        IBenefitOfferSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.QueryCandidatesAsync(scope, sessionId,
            body.ExpectedRevision, ToQuery(body.Query), ct)));
    }

    private static async Task<IResult> Selected(Guid sessionId, BenefitOfferQueryEnvelope body, HttpContext http,
        IBenefitOfferSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.QuerySelectedAsync(scope, sessionId,
            body.ExpectedRevision, ToQuery(body.Query), ct)));
    }

    private static async Task<IResult> Probe(Guid sessionId, BenefitOfferProbeBody body, HttpContext http,
        IBenefitOfferSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.ProbeAsync(scope, sessionId,
            body.ExpectedRevision, body.Ids ?? [], ct)));
    }

    private static async Task<IResult> Preview(Guid sessionId, BenefitOfferQueryEnvelope body, HttpContext http,
        IBenefitOfferSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.PreviewMatchingAsync(scope, sessionId,
            body.ExpectedRevision, ToQuery(body.Query), ct)));
    }

    private static async Task<IResult> Delta(Guid sessionId, BenefitOfferDeltaBody body, HttpContext http,
        IBenefitOfferSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.ApplyDeltaAsync(scope, sessionId,
            body.ExpectedRevision, body.OperationId, body.Add ?? [], body.Remove ?? [], ct)));
    }

    private static async Task<IResult> SelectAll(Guid sessionId, BenefitOfferSelectAllBody body, HttpContext http,
        IBenefitOfferSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.SelectAllMatchingAsync(scope, sessionId,
            body.ExpectedRevision, body.OperationId, ToQuery(body.Query), body.ExpectedMatchingCount,
            body.ConfirmedFingerprint ?? string.Empty, ct)));
    }

    private static async Task<IResult> Clear(Guid sessionId, BenefitOfferClearBody body, HttpContext http,
        IBenefitOfferSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.ClearAsync(scope, sessionId,
            body.ExpectedRevision, body.OperationId, ct)));
    }

    private static async Task<IResult> Confirm(Guid sessionId, BenefitOfferRevisionBody body, HttpContext http,
        IBenefitOfferSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.ConfirmSessionAsync(scope, sessionId,
            body.ExpectedRevision, ct)));
    }

    private static async Task<IResult> Cancel(Guid sessionId, BenefitOfferRevisionBody body, HttpContext http,
        IBenefitOfferSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.CancelSessionAsync(scope, sessionId,
            body.ExpectedRevision, ct)));
    }

    private static async Task<IResult> Revalidate(Guid selectionSetId, BenefitOfferRevalidateBody body, HttpContext http,
        IBenefitOfferSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.RevalidateSetAsync(scope, selectionSetId,
            body.ExpectedSetRevision, body.SpecialPriceMinor, ct)));
    }

    private static async Task<IResult> RemoveInvalid(Guid selectionSetId, BenefitOfferRemoveInvalidBody body, HttpContext http,
        IBenefitOfferSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var scope = await ScopeAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.RemoveInvalidAsync(scope, selectionSetId,
            body.ExpectedSetRevision, body.SpecialPriceMinor, body.OperationId, ct)));
    }
}

public sealed record BenefitOfferQueryBody(int Page, int PageSize, string[]? SearchTerms, long? PriceMin, long? PriceMax);
public sealed record BenefitOfferQueryEnvelope(long ExpectedRevision, BenefitOfferQueryBody Query);
public sealed record BeginBenefitOfferSelectionBody(Guid RequestId, Guid? SelectionSetId, long? ExpectedSetRevision,
    string? Currency, long SpecialPriceMinor);
public sealed record BenefitOfferProbeBody(long ExpectedRevision, Guid[]? Ids);
public sealed record BenefitOfferDeltaBody(long ExpectedRevision, Guid OperationId, Guid[]? Add, Guid[]? Remove);
public sealed record BenefitOfferSelectAllBody(long ExpectedRevision, Guid OperationId, BenefitOfferQueryBody Query,
    int ExpectedMatchingCount, string? ConfirmedFingerprint);
public sealed record BenefitOfferClearBody(long ExpectedRevision, Guid OperationId);
public sealed record BenefitOfferRevisionBody(long ExpectedRevision);
public sealed record BenefitOfferRevalidateBody(long ExpectedSetRevision, long SpecialPriceMinor);
public sealed record BenefitOfferRemoveInvalidBody(long ExpectedSetRevision, long SpecialPriceMinor, Guid OperationId);
