using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Promotion.Application.Promotions.Commands;

namespace Tooba.Promotion.Endpoints.Storefront;

/// <summary>Protected POST body only; owner handler resolves the authenticated customer and cart.
/// No coupon lookup, quote, reservation or disclosure in the HTTP layer.</summary>
public static class PromotionCheckoutCouponEndpoints
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/v1/storefront/promotion/checkout/coupon", ApplyAsync);

    private static async Task<IResult> ApplyAsync(ApplyPromotionCouponBody body, HttpContext context,
        ISender sender, ApiResponseFactory api, CancellationToken token)
    {
        context.Response.Headers.CacheControl = "no-store";
        return api.From(await sender.Send(body.ToCommand(), token));
    }
}

/// <summary>Raw code can be read from the POST body but is never serialized back.
/// The command is also redacted and only the opaque reference/expiry may be returned.</summary>
public sealed class ApplyPromotionCouponBody
{
    private string? code;
    public Guid CartId { get; init; }
    public int ExpectedCartVersion { get; init; }
    public string? Code { set => code = value; }

    public ApplyPromotionCouponCommand ToCommand() => new(CartId, ExpectedCartVersion, code);
}
