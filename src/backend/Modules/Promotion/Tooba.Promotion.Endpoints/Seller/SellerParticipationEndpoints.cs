using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;

namespace Tooba.Promotion.Endpoints.Seller;

/// <summary>
/// The authenticated seller's own participation inbox. Every read and write is scoped to the seller Party
/// resolved from authorization, never a route/body identity, so a seller can never see or answer another's letter.
/// </summary>
public static class SellerParticipationEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/v1/seller/promotion-participation-requests");
        group.MapGet("", List);
        group.MapGet("/{requestId:guid}", Get);
        group.MapGet("/{requestId:guid}/scope-members", ScopeMembers);
        group.MapPost("/{requestId:guid}/accept", Accept);
        group.MapPost("/{requestId:guid}/decline", Decline);
        group.MapPost("/{requestId:guid}/gift-replacement/quote", QuoteGiftReplacement);
        group.MapPost("/{requestId:guid}/gift-replacement", SubmitGiftReplacement);
        group.MapPost("/{requestId:guid}/gift-replacement/{proposalId:guid}/withdraw", WithdrawGiftReplacement);
    }

    private static async Task<IResult> List(string? status, int? page, int? pageSize, IPromotionSellerAuthorizer authorizer,
        ISender sender, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var sellerId = await authorizer.RequireSellerPartyIdAsync(context, token);
        return api.From(await sender.Send(new ListSellerParticipationInboxQuery(sellerId, status, page ?? 1, pageSize ?? 20), token));
    }

    private static async Task<IResult> Get(Guid requestId, IPromotionSellerAuthorizer authorizer,
        ISender sender, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var sellerId = await authorizer.RequireSellerPartyIdAsync(context, token);
        return api.From(await sender.Send(new GetSellerParticipationLetterQuery(sellerId, requestId), token));
    }

    private static async Task<IResult> ScopeMembers(Guid requestId, Guid? revisionId, string? termsFingerprint,
        string? kind, Guid? selectionSetId, long? setRevision, int? memberCount, int? page,
        IPromotionSellerAuthorizer authorizer, ISender sender, ApiResponseFactory api, HttpContext context,
        CancellationToken token)
    {
        var sellerId = await authorizer.RequireSellerPartyIdAsync(context, token);
        return api.From(await sender.Send(new ReadSellerParticipationScopePageQuery(sellerId, requestId,
            revisionId ?? Guid.Empty, termsFingerprint ?? "", kind ?? "", selectionSetId ?? Guid.Empty,
            setRevision ?? 0, memberCount ?? 0, page ?? 1), token));
    }

    private static async Task<IResult> Accept(Guid requestId, IPromotionSellerAuthorizer authorizer,
        ISender sender, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var sellerId = await authorizer.RequireSellerPartyIdAsync(context, token);
        return api.From(await sender.Send(new RespondCampaignParticipationCommand(sellerId, requestId, true), token));
    }

    private static async Task<IResult> Decline(Guid requestId, IPromotionSellerAuthorizer authorizer,
        ISender sender, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var sellerId = await authorizer.RequireSellerPartyIdAsync(context, token);
        return api.From(await sender.Send(new RespondCampaignParticipationCommand(sellerId, requestId, false), token));
    }

    private static async Task<IResult> QuoteGiftReplacement(Guid requestId, GiftReplacementQuoteBody body,
        IPromotionSellerAuthorizer authorizer, ISender sender, ApiResponseFactory api, HttpContext context,
        CancellationToken token)
    {
        var sellerId = await authorizer.RequireSellerPartyIdAsync(context, token);
        return api.From(await sender.Send(new QuoteSellerGiftReplacementCommand(sellerId, requestId,
            body.GiftRowId, body.ProposedRowKind ?? "", body.ProposedReferenceOfferId, body.ProposedBundleId,
            body.ProposedBundleRevision), token));
    }

    private static async Task<IResult> SubmitGiftReplacement(Guid requestId, SubmitGiftReplacementBody body,
        IPromotionSellerAuthorizer authorizer, ISender sender, ApiResponseFactory api, HttpContext context,
        CancellationToken token)
    {
        var sellerId = await authorizer.RequireSellerPartyIdAsync(context, token);
        var submission = new GiftReplacementSubmission(body.GiftRowId, body.ProposedRowKind ?? "",
            body.ProposedReferenceOfferId, body.ProposedBundleId, body.ProposedBundleRevision,
            body.OriginalTermsFingerprint ?? "", body.ProposedTermsFingerprint ?? "",
            body.TermsFingerprint ?? "");
        return api.From(await sender.Send(new SubmitSellerGiftReplacementCommand(sellerId, requestId,
            submission), token));
    }

    private static async Task<IResult> WithdrawGiftReplacement(Guid requestId, Guid proposalId,
        WithdrawGiftReplacementBody body, IPromotionSellerAuthorizer authorizer, ISender sender,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var sellerId = await authorizer.RequireSellerPartyIdAsync(context, token);
        return api.From(await sender.Send(new WithdrawSellerGiftReplacementCommand(sellerId, requestId,
            proposalId, body.ProposalVersion), token));
    }
}

public sealed record GiftReplacementQuoteBody(Guid GiftRowId, string? ProposedRowKind,
    Guid ProposedReferenceOfferId, Guid? ProposedBundleId, long? ProposedBundleRevision);

public sealed record SubmitGiftReplacementBody(Guid GiftRowId, string? ProposedRowKind,
    Guid ProposedReferenceOfferId, Guid? ProposedBundleId, long? ProposedBundleRevision,
    string? OriginalTermsFingerprint, string? ProposedTermsFingerprint, string? TermsFingerprint);

public sealed record WithdrawGiftReplacementBody(int ProposalVersion);
