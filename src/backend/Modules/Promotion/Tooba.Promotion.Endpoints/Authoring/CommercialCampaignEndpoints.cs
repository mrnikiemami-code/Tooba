using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Errors;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Endpoints.Authoring;

internal sealed record CampaignGridBody(GridQueryRequest Query, string Culture);

/// <summary>Actual commercial draft identity, not a merchandising or standalone promotion ID.</summary>
internal static class CommercialCampaignEndpoints
{
    internal static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/admin/promotion-campaigns/owner-capabilities", ReadOwnerCapabilities)
            .WithMetadata(new CampaignCustomerRouteAuthority(CampaignCustomerRouteOwner.Platform));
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
        group.MapPost(collection + "/query", QueryGrid).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapPost(collection, Create).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapGet(item, Read).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapGet(item + "/rules", ReadRules).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapPost(item + "/rules", AppendRule).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        if (!confirm) return;
        // Confirmation is the single server-side act that resolves recipients and collects consent.
        // It exists only on the administrator surfaces; a seller never confirms on a campaign it does not own.
        group.MapPost(item + "/confirm", Confirm).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapGet(item + "/participation", Participation).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapGet(item + "/participation/recipients", ParticipationRoster)
            .WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapPost(item + "/participation/exclude", Exclude)
            .WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapPost(item + "/participation/gift-replacement/approve", ApproveGiftReplacement)
            .WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapPost(item + "/participation/gift-replacement/reject", RejectGiftReplacement)
            .WithMetadata(new CampaignCustomerRouteAuthority(owner));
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

    private static async Task<IResult> ReadOwnerCapabilities(HttpContext context, CampaignCustomerAccess access,
        ICurrentEdition edition, CancellationToken token)
    {
        await RequireCollectionAsync(context, access, false, token);
        return Results.Ok(new { sellerOwnershipAvailable = edition.Current?.Edition == ToobaEdition.Marketplace });
    }

    private static async Task<IResult> List(int? page, int? pageSize, string? ownerScope, ISender sender,
        CampaignCustomerAccess access, ICurrentEdition edition, ApiResponseFactory api, HttpContext context,
        CancellationToken token)
    {
        var authorized = await RequireCollectionAsync(context, access, false, token);
        var sellerOwned = RequireListScope(context, edition, authorized.OwnerSellerId, ownerScope);
        return api.From(await sender.Send(new ListPromotionCampaignDraftsQuery(
            authorized.OwnerSellerId, page ?? 1, pageSize ?? 20, sellerOwned), token));
    }

    private static async Task<IResult> QueryGrid(CampaignGridBody body, string? ownerScope, ISender sender,
        CampaignCustomerAccess access, ICurrentEdition edition, ApiResponseFactory api, HttpContext context,
        CancellationToken token)
    {
        var authorized = await RequireCollectionAsync(context, access, false, token);
        var sellerOwned = RequireListScope(context, edition, authorized.OwnerSellerId, ownerScope);
        return api.From(await sender.Send(new QueryPromotionCampaignGrid(
            authorized.OwnerSellerId, sellerOwned, body.Query, body.Culture), token));
    }

    private static bool RequireListScope(HttpContext context, ICurrentEdition edition, Guid? authorizedOwnerSellerId,
        string? ownerScope)
    {
        if (ownerScope is null) return false;
        var routeOwner = context.GetEndpoint()?.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()?.Owner;
        // Seller-owned aggregation exists only on the Marketplace platform collection.
        if (ownerScope != "seller" || routeOwner != CampaignCustomerRouteOwner.Platform
            || edition.Current?.Edition != ToobaEdition.Marketplace || authorizedOwnerSellerId is not null)
            throw new SemanticException(new SemanticError(ownerScope == "seller"
                ? PromotionErrorCodes.Missing
                : PromotionErrorCodes.CampaignValidation));
        return true;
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
        var result = await sender.Send(new GetPromotionCampaignDraftQuery(authorized.Scope.Campaign), token);
        if (result.IsFailure) return api.From(result);
        if (result.Value.SellerPartyId != authorized.Grant.SellerPartyId)
            throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        return api.From(result);
    }

    // Confirmation is the only act that contacts sellers. The scope is the authored item scope being confirmed;
    // the owning command computes the scope fingerprint rather than trusting a client-supplied hash.
    private static async Task<IResult> Confirm(Guid campaignId, ConfirmCommercialCampaignBody body,
        CampaignCustomerAccess access, ISender sender, ICurrentEdition edition, ApiResponseFactory api,
        HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, true, token);
        // This endpoint initiates external consent, which neither SingleStore nor a seller-owned campaign requires.
        if (edition.Current?.Edition != ToobaEdition.Marketplace || authorized.Grant.SellerPartyId.HasValue)
            throw new SemanticException(new SemanticError(PromotionErrorCodes.CampaignConfirmRejected));
        var scope = authorized.Scope.Campaign;
        return api.From(await sender.Send(new ConfirmPromotionCampaignCommand(scope, body.ExpectedRevision,
            body.ResponseDeadline, ItemScopeEndpoints.ToSpec(body.Scope), body.Currency ?? "", body.Locale ?? "fa-IR"), token));
    }

    private static async Task<IResult> Participation(Guid campaignId, CampaignCustomerAccess access,
        ISender sender, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, false, token);
        var scope = authorized.Scope.Campaign;
        return api.From(await sender.Send(new GetCampaignParticipationSummaryQuery(scope), token));
    }

    private static async Task<IResult> ParticipationRoster(Guid campaignId, long? revision, int? page, string? search,
        CampaignCustomerAccess access, ISender sender, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, false, token);
        return api.From(await sender.Send(new GetCampaignParticipationRosterQuery(
            authorized.Scope.Campaign, revision ?? 0, page ?? 1, search), token));
    }

    private static async Task<IResult> Exclude(Guid campaignId, ExcludeCampaignParticipantBody body,
        CampaignCustomerAccess access, ISender sender, ApiResponseFactory api, HttpContext context,
        CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, true, token);
        var scope = authorized.Scope.Campaign;
        return api.From(await sender.Send(new ExcludeCampaignParticipantCommand(scope, body.CampaignRevision,
            body.SellerPartyId), token));
    }

    private static async Task<IResult> ApproveGiftReplacement(Guid campaignId,
        GiftReplacementDecisionBody body, CampaignCustomerAccess access, ISender sender, ApiResponseFactory api,
        HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, true, token);
        return api.From(await sender.Send(new ApproveCampaignGiftReplacementCommand(authorized.Scope,
            body.RequestId, body.ProposalId, body.ProposalVersion, body.TermsFingerprint ?? ""), token));
    }

    private static async Task<IResult> RejectGiftReplacement(Guid campaignId,
        GiftReplacementDecisionBody body, CampaignCustomerAccess access, ISender sender, ApiResponseFactory api,
        HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, true, token);
        return api.From(await sender.Send(new RejectCampaignGiftReplacementCommand(authorized.Scope,
            body.RequestId, body.ProposalId, body.ProposalVersion, body.TermsFingerprint ?? ""), token));
    }

    private static async Task<IResult> ReadRules(Guid campaignId, int? page, int? pageSize,
        CampaignCustomerAccess access, ISender sender, ApiResponseFactory api, HttpContext context,
        CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, false, token);
        var scope = authorized.Scope.Campaign;
        return api.From(await sender.Send(new ReadPromotionCampaignRulesQuery(scope, page ?? 1, pageSize ?? 20),
            token));
    }

    private static async Task<IResult> AppendRule(Guid campaignId, AppendPromotionCampaignRuleBody body,
        CampaignCustomerAccess access, ISender sender, ApiResponseFactory api, HttpContext context,
        CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, true, token);
        var scope = authorized.Scope.Campaign;
        return api.From(await sender.Send(new AppendPromotionCampaignRuleCommand(scope, body.Name ?? "",
            body.ExpectedRevision), token));
    }
}

// The scope is the authored item scope being confirmed; the deadline is absolute server-clock time.
public sealed record ConfirmCommercialCampaignBody(long ExpectedRevision, DateTimeOffset ResponseDeadline,
    ItemScopeSpecBody? Scope, string? Currency, string? Locale);

public sealed record ExcludeCampaignParticipantBody(long CampaignRevision, Guid SellerPartyId);

public sealed record GiftReplacementDecisionBody(Guid RequestId, Guid ProposalId, int ProposalVersion,
    string? TermsFingerprint);

public sealed record AppendPromotionCampaignRuleBody(string? Name, long ExpectedRevision);

// Creation identity is an opaque retry key, never an authority claim. Seller and market come from the authenticated boundary.
public sealed record CreateCommercialCampaignBody(string Name, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, Guid CreationId = default);
