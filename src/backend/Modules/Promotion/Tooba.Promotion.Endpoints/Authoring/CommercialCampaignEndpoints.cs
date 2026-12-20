using System.Security.Cryptography;
using System.Text;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Endpoints.Authoring;

/// <summary>Actual commercial draft identity, not a merchandising or standalone promotion ID.</summary>
internal static class CommercialCampaignEndpoints
{
    internal static void Map(IEndpointRouteBuilder app)
    {
        MapOwner(app.MapGroup("/v1/admin/promotion-campaigns"), CampaignCustomerRouteOwner.Platform,
            "/{campaignId:guid}", "", confirm: true);
        MapOwner(app.MapGroup("/v1/admin/promotion-campaigns"), CampaignCustomerRouteOwner.AdminSeller,
            "/{campaignId:guid}/seller/{sellerPartyId:guid}", "/seller/{sellerPartyId:guid}", confirm: true);
        MapOwner(app.MapGroup("/v1/seller/promotion-campaigns"), CampaignCustomerRouteOwner.Seller,
            "/{campaignId:guid}", "", confirm: false);
    }

    private static void MapOwner(RouteGroupBuilder group, CampaignCustomerRouteOwner owner, string item, string collection,
        bool confirm)
    {
        group.MapGet(collection, List).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapPost(collection, Create).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapGet(item, Read).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        if (!confirm) return;
        // Confirmation is the single server-side act that resolves recipients and collects consent.
        // It exists only on the administrator surfaces; a seller never confirms on a campaign it does not own.
        group.MapPost(item + "/confirm", Confirm).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapGet(item + "/participation", Participation).WithMetadata(new CampaignCustomerRouteAuthority(owner));
    }

    private static async Task<AuthorizedCampaignOwner> RequireCollectionAsync(HttpContext context,
        CampaignCustomerAccess access, bool mutate, CancellationToken token)
    {
        var owner = context.GetEndpoint()?.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()?.Owner
            ?? throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        Guid? requestedSeller = null;
        if (owner == CampaignCustomerRouteOwner.AdminSeller)
        {
            if (!Guid.TryParse(Convert.ToString(context.Request.RouteValues["sellerPartyId"]), out var seller) || seller == Guid.Empty)
                throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
            requestedSeller = seller;
        }
        return await access.RequireAuthorityAsync(context, owner, requestedSeller, mutate, token);
    }

    private static async Task<IResult> List(int? page, int? pageSize, ISender sender, CampaignCustomerAccess access,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var authorized = await RequireCollectionAsync(context, access, false, token);
        return api.From(await sender.Send(new ListPromotionCampaignDraftsQuery(authorized.OwnerSellerId, page ?? 1, pageSize ?? 20), token));
    }

    private static async Task<IResult> Create(CreateCommercialCampaignBody body, ISender sender,
        CampaignCustomerAccess access, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var authorized = await RequireCollectionAsync(context, access, true, token);
        if (body.CreationId == Guid.Empty)
            throw new SemanticException(new SemanticError(PromotionErrorCodes.CampaignValidation));
        var result = await sender.Send(new CreatePromotionCampaignDraftCommand(authorized.OwnerSellerId,
            body.Name, body.EffectiveFrom, body.EffectiveTo, body.CreationId), token);
        if (result.IsFailure) return api.From(result);
        if (result.Value.SellerPartyId != authorized.OwnerSellerId || result.Value.CampaignId != body.CreationId)
            throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        var owner = context.GetEndpoint()!.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()!.Owner;
        var path = (owner == CampaignCustomerRouteOwner.Seller ? "/v1/seller" : "/v1/admin")
            + "/promotion-campaigns/" + result.Value.CampaignId.ToString("D")
            + (owner == CampaignCustomerRouteOwner.AdminSeller ? "/seller/" + authorized.OwnerSellerId!.Value.ToString("D") : "");
        return api.Created(path, result);
    }

    private static async Task<IResult> Read(Guid campaignId, ISender sender, CampaignCustomerAccess access,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, false, token);
        var result = await sender.Send(new GetPromotionCampaignDraftQuery(new PromotionCampaignScope(campaignId, authorized.Grant.SellerPartyId)), token);
        if (result.IsFailure) return api.From(result);
        if (result.Value.SellerPartyId != authorized.Grant.SellerPartyId)
            throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        return api.From(result);
    }

    // Confirmation is the only act that contacts sellers. The scope is the authored item scope being confirmed;
    // the material-terms fingerprint is computed here from server-visible terms so a browser can never supply one.
    private static async Task<IResult> Confirm(Guid campaignId, ConfirmCommercialCampaignBody body,
        CampaignCustomerAccess access, ICampaignParticipationStore store, ApiResponseFactory api,
        HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, true, token);
        var scope = new PromotionCampaignScope(campaignId, authorized.Grant.SellerPartyId);
        var spec = ItemScopeEndpoints.ToSpec(body.Scope);
        var fingerprint = MaterialFingerprint(campaignId, body.ExpectedRevision, body.ResponseDeadline,
            (body.Currency ?? "").Trim().ToUpperInvariant(), spec);
        var request = new ConfirmPromotionCampaignRequest(scope, body.ExpectedRevision, body.ResponseDeadline,
            spec, (body.Currency ?? "").Trim().ToUpperInvariant(), body.Locale ?? "fa-IR", fingerprint);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.ConfirmAsync(request, token)));
    }

    private static async Task<IResult> Participation(Guid campaignId, CampaignCustomerAccess access,
        ICampaignParticipationStore store, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, false, token);
        var scope = new PromotionCampaignScope(campaignId, authorized.Grant.SellerPartyId);
        return api.From(await PromotionOperation.ExecuteAsync(() => store.GetSummaryAsync(scope, token)));
    }

    private static string MaterialFingerprint(Guid campaignId, long expectedRevision, DateTimeOffset deadline,
        string currency, PromotionItemScopeSpec spec)
    {
        var builder = new StringBuilder();
        builder.Append(campaignId.ToString("D")).Append('|').Append(expectedRevision).Append('|')
            .Append(deadline.ToString("O")).Append('|').Append(currency).Append('|').Append(Canonical(spec));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()))).ToLowerInvariant();
    }

    // Order-insensitive read-set/ref-id canonicalization so a replay with the same authored terms is recognized.
    private static string Canonical(PromotionItemScopeSpec spec)
    {
        var direct = spec.Direct is { } d
            ? string.Join(';', "o", string.Join(',', Sorted(d.OfferIds)), "p", string.Join(',', Sorted(d.ProductIds)),
                "v", string.Join(',', Sorted(d.VariantIds)), "os", SetRef(d.OfferSet), "ps", SetRef(d.ProductSet),
                "vs", SetRef(d.VariantSet))
            : "-";
        return "m=" + (spec.Mode ?? "") + "|d=" + direct + "|y=" + CanonicalNode(spec.Dynamic);
    }

    private static string SetRef(PromotionItemScopeSelectionRef? r) =>
        r is null ? "-" : r.SelectionSetId.ToString("D") + ":" + r.SetRevision + ":" + r.MemberCount;

    private static string CanonicalNode(PromotionItemScopeSelector? node)
    {
        if (node is null) return "-";
        var children = node.Children is { Count: > 0 }
            ? string.Join(',', node.Children.Select(CanonicalNode))
            : "-";
        return "(" + (node.Kind ?? "") + ":" + (node.Operator ?? "") + ":" + (node.Field ?? "") + ":"
            + (node.LeafOperator ?? "") + ":" + string.Join(',', Sorted(node.RefIds)) + ":" + (node.From ?? "")
            + ":" + (node.To ?? "") + ":" + (node.Currency ?? "") + ":" + children + ")";
    }

    private static IEnumerable<string> Sorted(IEnumerable<Guid>? ids) =>
        (ids ?? []).Select(x => x.ToString("D")).OrderBy(x => x, StringComparer.Ordinal);

    private static IEnumerable<string> Sorted(IEnumerable<string>? values) =>
        (values ?? []).Select(v => (v ?? "").Trim().ToLowerInvariant()).Where(v => v.Length > 0).OrderBy(v => v, StringComparer.Ordinal);
}

// The scope is the authored item scope being confirmed; the deadline is absolute server-clock time.
public sealed record ConfirmCommercialCampaignBody(long ExpectedRevision, DateTimeOffset ResponseDeadline,
    ItemScopeSpecBody? Scope, string? Currency, string? Locale);

// Creation identity is an opaque retry key, never an authority claim. Seller and market come from the authenticated boundary.
public sealed record CreateCommercialCampaignBody(string Name, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, Guid CreationId = default);
