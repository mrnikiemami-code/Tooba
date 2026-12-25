#pragma warning disable CS1591
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Endpoints.Admin;
using Tooba.Promotion.Endpoints.Seller;

namespace Tooba.Promotion.Endpoints.Authoring;

internal sealed record ItemScopeRouteAuthority(bool Admin, bool SellerFromRoute);

/// <summary>Thin module-owned HTTP boundary for the single server-side item-scope resolver and generic selection sets.</summary>
public static class ItemScopeEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        MapRoutes(app.MapGroup("/v1/admin/promotion-item-scopes").WithMetadata(new ItemScopeRouteAuthority(true, false)));
        MapRoutes(app.MapGroup("/v1/admin/promotion-item-scopes/seller/{sellerPartyId:guid}").WithMetadata(new ItemScopeRouteAuthority(true, true)));
        MapRoutes(app.MapGroup("/v1/seller/promotion-item-scopes").WithMetadata(new ItemScopeRouteAuthority(false, false)));
    }

    private static void MapRoutes(RouteGroupBuilder group)
    {
        group.MapPost("/resolve", Resolve);
        group.MapPost("/matched", Matched);
        group.MapPost("/bundle-prices", BundlePrices);
        group.MapPost("/seller-roster", SellerRoster);
        group.MapPost("/selections/edit-sessions", Begin);
        var sessions = group.MapGroup("/selections/edit-sessions/{sessionId:guid}");
        sessions.MapGet("", GetSession);
        sessions.MapPost("/candidates/query", Candidates);
        sessions.MapPost("/selected/query", Selected);
        sessions.MapPost("/probe", Probe);
        sessions.MapPost("/matching/preview", PreviewMatching);
        sessions.MapPost("/delta", Delta);
        sessions.MapPost("/select-all", SelectAll);
        sessions.MapPost("/clear", Clear);
        sessions.MapPost("/confirm", Confirm);
        sessions.MapPost("/cancel", Cancel);
        group.MapGet("/selections/sets/{selectionSetId:guid}", GetSet);
    }

    private static async Task<Guid?> OwnerSellerAsync(HttpContext http, CancellationToken token)
    {
        var authority = http.GetEndpoint()?.Metadata.GetMetadata<ItemScopeRouteAuthority>()
            ?? throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        if (!authority.Admin)
        {
            var sellerId = await http.RequestServices.GetRequiredService<IPromotionSellerAuthorizer>().RequireSellerPartyIdAsync(http, token);
            if (sellerId == Guid.Empty) throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
            return sellerId;
        }
        await http.RequestServices.GetRequiredService<IPromotionAdminAuthorizer>().RequireAuthorizedAsync(http, token);
        if (!authority.SellerFromRoute) return null;
        if (!Guid.TryParse(Convert.ToString(http.Request.RouteValues["sellerPartyId"]), out var requested) || requested == Guid.Empty)
            throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        return requested;
    }

    internal static PromotionItemScopeSpec ToSpec(ItemScopeSpecBody? body)
    {
        if (body is null) return new PromotionItemScopeSpec("none", null, null);
        PromotionItemScopeDirect? direct = null;
        if (body.Direct is { } d)
        {
            PromotionItemScopeSelectionRef? Ref(ItemScopeSelectionRefBody? r) =>
                r is null || r.SelectionSetId == Guid.Empty ? null : new PromotionItemScopeSelectionRef(r.SelectionSetId, r.SetRevision, r.MemberCount);
            direct = new PromotionItemScopeDirect(
                d.OfferIds, d.ProductIds, d.VariantIds,
                Ref(d.OfferSet), Ref(d.ProductSet), Ref(d.VariantSet), d.BundleRevisions);
        }
        PromotionItemScopeSelector? dynamic = null;
        if (body.Dynamic is { } node) dynamic = ToSelector(node);
        return new PromotionItemScopeSpec(body.Mode ?? "none", direct, dynamic);
    }

    private static PromotionItemScopeSelector ToSelector(ItemScopeSelectorBody node) => new(
        node.Kind ?? "group",
        node.Operator,
        node.Field,
        node.LeafOperator,
        node.RefIds,
        node.From,
        node.To,
        node.Currency,
        node.Children?.Select(ToSelector).ToArray());

    private static async Task<IResult> Resolve(ItemScopeResolveBody body, HttpContext http, IPromotionItemScopeResolver resolver,
        ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => resolver.ResolveAsync(
            new PromotionItemScopeResolveRequest(owner, body.Currency ?? string.Empty, body.Locale ?? "fa-IR", ToSpec(body.Scope), body.StrictlyAbovePrice), ct)));
    }

    private static async Task<IResult> Matched(ItemScopeMatchedBody body, HttpContext http, IPromotionItemScopeResolver resolver,
        ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => resolver.QueryMatchedAsync(
            new PromotionItemScopeMatchedRequest(owner, body.Currency ?? string.Empty, body.Locale ?? "fa-IR", ToSpec(body.Scope), body.Search, body.Page), ct)));
    }

    private static async Task<IResult> BundlePrices(ItemScopeBundlePriceBody body, HttpContext http, ISender sender,
        ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await sender.Send(new GetItemScopeBundlePricesQuery(
            new PromotionBundlePriceReadRequest(owner, body.Currency ?? string.Empty, body.BundleRevisions)), ct));
    }

    private static async Task<IResult> SellerRoster(ItemScopeRosterBody body, HttpContext http, ISender sender,
        ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        var page = body.Page <= 0 ? 1 : body.Page;
        return api.From(await sender.Send(new GetItemScopeSellerRosterQuery(
            new PromotionItemScopeSellerRosterRequest(owner, body.Currency ?? string.Empty, body.Locale ?? "fa-IR", ToSpec(body.Scope), body.Search, page)), ct));
    }

    private static async Task<PromotionItemScopeSessionSnapshot> RequireEditingAsync(HttpContext http, Guid sessionId, long expectedRevision,
        IPromotionItemScopeSelectionStore store, Guid? owner, CancellationToken ct)
    {
        if (expectedRevision < 1) throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionInvalid);
        var session = await store.GetSessionAsync(new PromotionItemScopeSelectionOwner(owner), sessionId, ct);
        if (session.State != "editing" || session.Revision != expectedRevision)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        return session;
    }

    private static PromotionItemScopeSelectionQuery ToQuery(ItemScopeQueryBody body)
    {
        if (body.Page < 1 || body.Page > 100000 || body.PageSize < 1 || body.PageSize > 20 || (body.SearchTerms?.Length ?? 0) > 5)
            throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionInvalid);
        return new PromotionItemScopeSelectionQuery(body.Page, body.PageSize, body.SearchTerms ?? []);
    }

    private static async Task<IResult> Begin(ItemScopeBeginBody body, HttpContext http, IPromotionItemScopeSelectionStore store,
        ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.BeginSessionAsync(
            new PromotionItemScopeSelectionOwner(owner), body.RequestId, body.SelectionSetId, body.ExpectedSetRevision,
            body.Kind ?? string.Empty, (body.Currency ?? string.Empty).Trim().ToUpperInvariant(), ct)));
    }

    private static async Task<IResult> GetSession(Guid sessionId, HttpContext http, IPromotionItemScopeSelectionStore store,
        ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.GetSessionAsync(new PromotionItemScopeSelectionOwner(owner), sessionId, ct)));
    }

    private static async Task<IResult> GetSet(Guid selectionSetId, HttpContext http, IPromotionItemScopeSelectionStore store,
        ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.GetSetAsync(new PromotionItemScopeSelectionOwner(owner), selectionSetId, ct)));
    }

    private static async Task<IResult> Candidates(Guid sessionId, ItemScopeEnvelopeBody body, HttpContext http,
        IPromotionItemScopeSelectionStore store, IPromotionItemScopeResolver resolver, ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(async () =>
        {
            var session = await RequireEditingAsync(http, sessionId, body.ExpectedRevision, store, owner, ct);
            var query = ToQuery(body.Query);
            var page = await resolver.QuerySelectionCandidatesAsync(owner, session.Currency, session.Kind, query.SearchTerms,
                query.Page, query.PageSize, "fa-IR", ct);
            return new ItemScopeCandidateResponse(page.Ids, page.TotalCount, session.Revision);
        }));
    }

    private static async Task<IResult> Selected(Guid sessionId, ItemScopeEnvelopeBody body, HttpContext http,
        IPromotionItemScopeSelectionStore store, IPromotionItemScopeResolver resolver, ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(async () =>
        {
            var session = await RequireEditingAsync(http, sessionId, body.ExpectedRevision, store, owner, ct);
            var query = ToQuery(body.Query);
            var filterIds = query.SearchTerms.Count > 0
                ? await resolver.SearchSelectedIdsAsync(owner, session.Currency, session.Kind, query.SearchTerms, ct)
                : null;
            return await store.QuerySelectedAsync(new PromotionItemScopeSelectionOwner(owner), sessionId, body.ExpectedRevision,
                filterIds, query.Page, query.PageSize, ct);
        }));
    }

    private static async Task<IResult> Probe(Guid sessionId, ItemScopeProbeBody body, HttpContext http,
        IPromotionItemScopeSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.ProbeAsync(
            new PromotionItemScopeSelectionOwner(owner), sessionId, body.ExpectedRevision, body.Ids ?? [], ct)));
    }

    private static async Task<IResult> PreviewMatching(Guid sessionId, ItemScopeEnvelopeBody body, HttpContext http,
        IPromotionItemScopeSelectionStore store, IPromotionItemScopeResolver resolver, ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(async () =>
        {
            var session = await RequireEditingAsync(http, sessionId, body.ExpectedRevision, store, owner, ct);
            var query = ToQuery(body.Query);
            return await resolver.PreviewSelectionMatchingAsync(owner, session.Currency, session.Kind, query.SearchTerms, ct);
        }));
    }

    private static async Task<IResult> Delta(Guid sessionId, ItemScopeDeltaBody body, HttpContext http,
        IPromotionItemScopeSelectionStore store, IPromotionItemScopeResolver resolver, ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(async () =>
        {
            var add = body.Add ?? [];
            var remove = body.Remove ?? [];
            if (add.Length > 200 || remove.Length > 200 || add.Length + remove.Length > 200)
                throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionInvalid);
            var session = await store.GetSessionAsync(new PromotionItemScopeSelectionOwner(owner), sessionId, ct);
            if (session.State != "editing" || session.Revision != body.ExpectedRevision)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            if (add.Length > 0)
            {
                var valid = await resolver.FilterExistingCandidateIdsAsync(owner, session.Currency, session.Kind, add, ct);
                if (valid.Count != add.Distinct().Count())
                    throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionOfferIneligible);
            }
            return await store.ApplyDeltaAsync(new PromotionItemScopeSelectionOwner(owner), sessionId, body.ExpectedRevision,
                body.OperationId, add, remove, ct);
        }));
    }

    private static async Task<IResult> SelectAll(Guid sessionId, ItemScopeSelectAllBody body, HttpContext http,
        IPromotionItemScopeSelectionStore store, IPromotionItemScopeResolver resolver, ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(async () =>
        {
            var session = await RequireEditingAsync(http, sessionId, body.ExpectedRevision, store, owner, ct);
            var query = ToQuery(body.Query);
            var preview = await resolver.PreviewSelectionMatchingAsync(owner, session.Currency, session.Kind, query.SearchTerms, ct);
            if (preview.MatchingCount != body.ExpectedMatchingCount || preview.Fingerprint != body.ConfirmedFingerprint)
                throw new ContractOperationException(PromotionErrorCodes.BenefitSelectionMatchingChanged);
            var ids = await resolver.ListAllSelectionCandidateIdsAsync(owner, session.Currency, session.Kind, query.SearchTerms, ct);
            return await store.SelectAllMatchingAsync(new PromotionItemScopeSelectionOwner(owner), sessionId, body.ExpectedRevision,
                body.OperationId, ids, ct);
        }));
    }

    private static async Task<IResult> Clear(Guid sessionId, ItemScopeOperationBody body, HttpContext http,
        IPromotionItemScopeSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.ClearAsync(
            new PromotionItemScopeSelectionOwner(owner), sessionId, body.ExpectedRevision, body.OperationId, ct)));
    }

    private static async Task<IResult> Confirm(Guid sessionId, ItemScopeRevisionBody body, HttpContext http,
        IPromotionItemScopeSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.ConfirmSessionAsync(
            new PromotionItemScopeSelectionOwner(owner), sessionId, body.ExpectedRevision, ct)));
    }

    private static async Task<IResult> Cancel(Guid sessionId, ItemScopeRevisionBody body, HttpContext http,
        IPromotionItemScopeSelectionStore store, ApiResponseFactory api, CancellationToken ct)
    {
        var owner = await OwnerSellerAsync(http, ct);
        return api.From(await PromotionOperation.ExecuteAsync(async () =>
        {
            await store.CancelSessionAsync(new PromotionItemScopeSelectionOwner(owner), sessionId, body.ExpectedRevision, ct);
            return true;
        }));
    }
}

public sealed record ItemScopeSelectionRefBody(Guid SelectionSetId, long SetRevision, int MemberCount);
public sealed record ItemScopeDirectBody(Guid[]? OfferIds, Guid[]? ProductIds, Guid[]? VariantIds,
    ItemScopeSelectionRefBody? OfferSet, ItemScopeSelectionRefBody? ProductSet, ItemScopeSelectionRefBody? VariantSet,
    ScopedBundleKey[]? BundleRevisions = null);
public sealed record ItemScopeSelectorBody(string? Kind, string? Operator, string? Field, string? LeafOperator,
    string[]? RefIds, string? From, string? To, string? Currency, ItemScopeSelectorBody[]? Children);
public sealed record ItemScopeSpecBody(string? Mode, ItemScopeDirectBody? Direct, ItemScopeSelectorBody? Dynamic);
public sealed record ItemScopeResolveBody(string? Currency, string? Locale, ItemScopeSpecBody? Scope, decimal? StrictlyAbovePrice);
public sealed record ItemScopeMatchedBody(string? Currency, string? Locale, ItemScopeSpecBody? Scope, string? Search, int Page);
public sealed record ItemScopeBundlePriceBody(string? Currency, ScopedBundleKey[]? BundleRevisions);
public sealed record ItemScopeRosterBody(string? Currency, string? Locale, ItemScopeSpecBody? Scope, string? Search, int Page);
public sealed record ItemScopeQueryBody(int Page, int PageSize, string[]? SearchTerms);
public sealed record ItemScopeBeginBody(Guid RequestId, Guid? SelectionSetId, long? ExpectedSetRevision, string? Kind, string? Currency);
public sealed record ItemScopeEnvelopeBody(long ExpectedRevision, ItemScopeQueryBody Query);
public sealed record ItemScopeProbeBody(long ExpectedRevision, Guid[]? Ids);
public sealed record ItemScopeDeltaBody(long ExpectedRevision, Guid OperationId, Guid[]? Add, Guid[]? Remove);
public sealed record ItemScopeSelectAllBody(long ExpectedRevision, Guid OperationId, ItemScopeQueryBody Query, int ExpectedMatchingCount, string ConfirmedFingerprint);
public sealed record ItemScopeOperationBody(long ExpectedRevision, Guid OperationId);
public sealed record ItemScopeRevisionBody(long ExpectedRevision);
public sealed record ItemScopeCandidateResponse(IReadOnlyList<Guid> Ids, int TotalCount, long Revision);
