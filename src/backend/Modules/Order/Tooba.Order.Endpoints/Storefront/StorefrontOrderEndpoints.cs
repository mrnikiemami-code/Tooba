using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks.Presentation;
using Tooba.BuildingBlocks.Results;
using Tooba.Order.Application.Storefront.Checkout.Commands.SubmitStorefrontCheckout;
using Tooba.Order.Application.Storefront.Checkout.Queries.GetStorefrontCheckout;
using Tooba.Order.Application.Storefront.Checkout.Queries.GetStorefrontPaymentDraft;
using Tooba.Order.Application.Storefront.Checkout.Queries.GetStorefrontPromotionQuote;
using Tooba.Order.Application.Storefront.Checkout.Queries.GetStorefrontPromotionCheckoutContext;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Application.Storefront.Checkout.Queries.PreviewStorefrontCheckout;
using Tooba.Order.Application.Storefront.Geography;
using Tooba.Order.Application.Storefront.Models;
using Tooba.Order.Application.Storefront.PendingPayment.Commands.CancelPendingCheckout;
using Tooba.Order.Application.Storefront.PendingPayment.Commands.HidePendingPaymentCard;
using Tooba.Order.Application.Storefront.PendingPayment.Commands.RetryPendingCheckoutReservation;
using Tooba.Order.Application.Storefront.PendingPayment.Queries;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Application.Storefront.Shipping.Commands.CommitStorefrontShipping;
using Tooba.Order.Application.Storefront.Shipping.Commands.SaveStorefrontShippingSelection;
using Tooba.Order.Application.Storefront.Shipping.Queries.ProjectStorefrontShipping;
using Tooba.Order.Application.Storefront.Services;

namespace Tooba.Order.Endpoints.Storefront;

internal static class StorefrontOrderEndpoints
{
    internal static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/v1/storefront");
        group.MapPost("/pending-payments", ListPendingPaymentsAsync);
        group.MapPost("/checkout/{checkoutId:guid}/cancel", CancelPendingCheckoutAsync);
        group.MapPost("/checkout/{checkoutId:guid}/hide-pending-card", HidePendingCardAsync);
        group.MapPost("/checkout/{checkoutId:guid}/retry-reservation", RetryPendingCheckoutReservationAsync);
        group.MapPost("/checkout/preview", PreviewCheckoutAsync);
        group.MapPost("/checkout", SubmitCheckoutAsync);
        group.MapGet("/checkout/{checkoutId:guid}", GetCheckoutAsync);
        group.MapPost("/shipping/projection", ProjectShippingAsync);
        group.MapPut("/shipping/selection", SaveShippingSelectionAsync);
        group.MapPost("/shipping/commit", CommitShippingAsync);
        group.MapGet("/cart/{cartId:guid}/payment-draft", GetPaymentDraftAsync);
        group.MapPost("/cart/{cartId:guid}/promotion-quote-v2", GetPromotionQuoteAsync);
        group.MapGet("/cart/{cartId:guid}/promotion-checkout-context", GetPromotionCheckoutContextAsync);
        group.MapGet("/geography/provinces", (ApiResponseFactory api) =>
            api.From(Result.Success(StorefrontIranGeography.Provinces)));
    }

    private static async Task<IResult> ListPendingPaymentsAsync(
        StorefrontPendingPaymentQueryRequest? body,
        ISender sender,
        ApiResponseFactory api,
        CancellationToken ct) =>
        api.From(await sender.Send(new ListStorefrontPendingPaymentsQuery(body), ct));

    private static async Task<IResult> CancelPendingCheckoutAsync(
        Guid checkoutId,
        HttpRequest request,
        ISender sender,
        ApiResponseFactory api,
        CancellationToken ct) =>
        api.From(await sender.Send(
            new CancelPendingCheckoutCommand(
                checkoutId,
                await ReadOptionalCartIdAsync(request, ct),
                ReadGuestSecret(request)),
            ct));

    private static async Task<IResult> HidePendingCardAsync(
        Guid checkoutId,
        HttpRequest request,
        ISender sender,
        ApiResponseFactory api,
        CancellationToken ct) =>
        api.From(await sender.Send(
            new HidePendingPaymentCardCommand(
                checkoutId,
                await ReadOptionalCartIdAsync(request, ct),
                ReadGuestSecret(request)),
            ct));

    private static async Task<IResult> RetryPendingCheckoutReservationAsync(
        Guid checkoutId,
        HttpRequest request,
        ISender sender,
        IOrderStorefrontCheckoutIdentityGate gate,
        ApiResponseFactory api,
        CancellationToken ct)
    {
        await gate.EnsureCheckoutActorAsync(ct);
        return api.From(await sender.Send(
            new RetryPendingCheckoutReservationCommand(
                checkoutId,
                await ReadOptionalCartIdAsync(request, ct),
                ReadGuestSecret(request)),
            ct));
    }

    private static async Task<IResult> PreviewCheckoutAsync(
        Guid cartId,
        ISender sender,
        IOrderStorefrontCheckoutIdentityGate gate,
        ApiResponseFactory api,
        HttpRequest request,
        string? couponCode = null,
        CancellationToken ct = default)
    {
        await gate.EnsureCheckoutActorAsync(ct);
        return api.From(await sender.Send(
            new PreviewStorefrontCheckoutQuery(
                cartId,
                ReadGuestSecret(request),
                couponCode ?? request.Query["couponCode"].FirstOrDefault()),
            ct));
    }

    private static async Task<IResult> SubmitCheckoutAsync(
        StorefrontSubmitCheckoutRequest body,
        ISender sender,
        IOrderStorefrontCheckoutIdentityGate gate,
        ApiResponseFactory api,
        HttpRequest request,
        CancellationToken ct)
    {
        await gate.EnsureCheckoutActorAsync(ct);
        return api.From(await sender.Send(
            new SubmitStorefrontCheckoutCommand(
                body.CartId,
                ReadGuestSecret(request),
                body.ExpectedCartVersion,
                body.IdempotencyKey,
                body.Shipping,
                body.CouponCode, body.PromotionQuoteVersion, body.PromotionAcceptance),
            ct));
    }

    private static async Task<IResult> GetCheckoutAsync(
        Guid checkoutId,
        ISender sender,
        ApiResponseFactory api,
        HttpRequest request,
        CancellationToken ct) =>
        api.From(await sender.Send(
            new GetStorefrontCheckoutQuery(
                checkoutId,
                await ReadOptionalCartIdAsync(request, ct),
                ReadGuestSecret(request)),
            ct));

    private static async Task<IResult> ProjectShippingAsync(
        StorefrontShippingProjectionRequest body,
        ISender sender,
        IOrderStorefrontCheckoutIdentityGate gate,
        ApiResponseFactory api,
        HttpRequest request,
        CancellationToken ct)
    {
        await gate.EnsureCheckoutActorAsync(ct);
        return api.From(await sender.Send(
            new ProjectStorefrontShippingQuery(
                body.CartId,
                ReadGuestSecret(request),
                body.ProvinceName,
                body.MethodCode,
                body.Language,
                body.CityName,
                body.Destination,
                body.CouponCode, body.PromotionInput),
            ct));
    }

    private static async Task<IResult> SaveShippingSelectionAsync(
        StorefrontShippingSelectionRequest body,
        ISender sender,
        IOrderStorefrontCheckoutIdentityGate gate,
        ApiResponseFactory api,
        HttpRequest request,
        CancellationToken ct)
    {
        await gate.EnsureCheckoutActorAsync(ct);
        return api.From(await sender.Send(
            new SaveStorefrontShippingSelectionCommand(body, ReadGuestSecret(request)),
            ct));
    }

    private static async Task<IResult> GetPromotionCheckoutContextAsync(Guid cartId, ISender sender,
        ApiResponseFactory api, HttpRequest request, CancellationToken ct)
    {
        // Cart ownership is checked by the owner query. This routing context grants no checkout access.
        return api.From(await sender.Send(new GetStorefrontPromotionCheckoutContextQuery(cartId, ReadGuestSecret(request)), ct));
    }

    private static async Task<IResult> GetPromotionQuoteAsync(Guid cartId, StorefrontPromotionQuoteInput body,
        ISender sender, IOrderStorefrontCheckoutIdentityGate gate, ApiResponseFactory api,
        HttpRequest request, CancellationToken ct)
    {
        await gate.EnsureCheckoutActorAsync(ct);
        return api.From(await sender.Send(new GetStorefrontPromotionQuoteQuery(cartId, ReadGuestSecret(request), body), ct));
    }

    private static async Task<IResult> GetPaymentDraftAsync(
        Guid cartId,
        ISender sender,
        IOrderStorefrontCheckoutIdentityGate gate,
        ApiResponseFactory api,
        HttpRequest request,
        CancellationToken ct)
    {
        await gate.EnsureCheckoutActorAsync(ct);
        return api.From(await sender.Send(
            new GetStorefrontPaymentDraftQuery(
                cartId,
                ReadGuestSecret(request),
                request.Query["couponCode"].FirstOrDefault()),
            ct));
    }

    private static async Task<IResult> CommitShippingAsync(
        StorefrontShippingCommitRequest body,
        ISender sender,
        IOrderStorefrontCheckoutIdentityGate gate,
        ApiResponseFactory api,
        HttpRequest request,
        CancellationToken ct)
    {
        await gate.EnsureCheckoutActorAsync(ct);
        return api.From(await sender.Send(
            new CommitStorefrontShippingCommand(
                body.CartId,
                ReadGuestSecret(request),
                body.ExpectedCartVersion,
                body.IdempotencyKey,
                body.CouponCode,
                body.ExpectedSelectionRevision, body.PromotionQuoteVersion, body.PromotionAcceptance),
            ct));
    }

    private static async Task<Guid> ReadOptionalCartIdAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.Query.TryGetValue("cartId", out var query)
            && Guid.TryParse(query.ToString(), out var fromQuery)
            && fromQuery != Guid.Empty)
        {
            return fromQuery;
        }

        try
        {
            if (!request.HasJsonContentType() || request.ContentLength is 0)
            {
                return Guid.Empty;
            }

            var body = await request.ReadFromJsonAsync<StorefrontPaymentCartRequest>(cancellationToken);
            return body?.CartId ?? Guid.Empty;
        }
        catch (BadHttpRequestException)
        {
            return Guid.Empty;
        }
        catch (System.Text.Json.JsonException)
        {
            return Guid.Empty;
        }
    }

    private static string? ReadGuestSecret(HttpRequest request)
    {
        if (request.Headers.TryGetValue("X-Tooba-Guest-Secret", out var header) && !string.IsNullOrWhiteSpace(header))
        {
            return header.ToString();
        }

        return request.Cookies.TryGetValue("tooba_guest_secret", out var cookie) ? cookie : null;
    }
}
