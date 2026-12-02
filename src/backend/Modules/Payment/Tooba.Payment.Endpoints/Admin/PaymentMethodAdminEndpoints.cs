using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks.Presentation;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.Payment.Application.Admin.Commands;
using Tooba.Payment.Application.Admin.Models;
using Tooba.Payment.Application.Admin.Queries;

namespace Tooba.Payment.Endpoints.Admin;

/// <summary>Thin admin CRUD routes for the central payment-method reference.</summary>
public static class PaymentMethodAdminEndpoints
{
    /// <summary>Maps admin payment-method routes under /v1/admin.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var group = app.MapGroup("/v1/admin/payment-methods");
        group.MapGet("/", ListAsync);
        group.MapGet("/manage-capability", ManageCapabilityAsync);
        group.MapGet("/{paymentMethodId:guid}", GetAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{paymentMethodId:guid}", UpdateAsync);
        group.MapDelete("/{paymentMethodId:guid}", DeleteAsync);
    }

    // Authorization-only probe: uses the exact mutation gate, without dispatching a write.
    private static async Task<IResult> ManageCapabilityAsync(
        IAdminPanelAccess adminAccess,
        IAuthorizationService authz,
        ICurrentEdition edition,
        ICurrentTenant tenant,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        context.Response.Headers["Cache-Control"] = "no-store";
        await RequireManageAsync(context, adminAccess, authz, edition, tenant, cancellationToken);
        return Microsoft.AspNetCore.Http.Results.NoContent();
    }

    private static async Task<IResult> ListAsync(
        bool? includeInactive,
        ISender sender,
        IPaymentAdminAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await authorizer.RequireAuthorizedAsync(context, cancellationToken);
        return api.From(await sender.Send(new ListPaymentMethodsQuery(includeInactive ?? true), cancellationToken));
    }

    private static async Task<IResult> GetAsync(
        Guid paymentMethodId,
        ISender sender,
        IPaymentAdminAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await authorizer.RequireAuthorizedAsync(context, cancellationToken);
        return api.From(await sender.Send(new GetPaymentMethodQuery(paymentMethodId), cancellationToken));
    }

    private static async Task<IResult> CreateAsync(
        PaymentMethodCreateRequest body,
        ISender sender,
        IAdminPanelAccess adminAccess,
        IAuthorizationService authz,
        ICurrentEdition edition,
        ICurrentTenant tenant,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await RequireManageAsync(context, adminAccess, authz, edition, tenant, cancellationToken);
        var command = new CreatePaymentMethodCommand(
            body.Code ?? string.Empty,
            body.Name ?? string.Empty,
            body.AccountingCode,
            body.MethodType ?? string.Empty,
            body.IsActive ?? true,
            body.SortOrder ?? 0,
            body.Translations?.Select(x => new PaymentMethodTranslationInput(x.LanguageId, x.Name ?? string.Empty)).ToList() ?? []);
        var result = await sender.Send(command, cancellationToken);
        return result.IsSuccess
            ? api.Created($"/v1/admin/payment-methods/{result.Value!.Id}", result)
            : api.From(result);
    }

    private static async Task<IResult> UpdateAsync(
        Guid paymentMethodId,
        PaymentMethodUpdateRequest body,
        ISender sender,
        IAdminPanelAccess adminAccess,
        IAuthorizationService authz,
        ICurrentEdition edition,
        ICurrentTenant tenant,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await RequireManageAsync(context, adminAccess, authz, edition, tenant, cancellationToken);
        var command = new UpdatePaymentMethodCommand(
            paymentMethodId,
            body.Name ?? string.Empty,
            body.AccountingCode,
            body.MethodType ?? string.Empty,
            body.IsActive ?? true,
            body.SortOrder ?? 0,
            body.Translations?.Select(x => new PaymentMethodTranslationInput(x.LanguageId, x.Name ?? string.Empty)).ToList() ?? [],
            body.ExpectedUpdatedAt);
        return api.From(await sender.Send(command, cancellationToken));
    }

    private static async Task<IResult> DeleteAsync(
        Guid paymentMethodId,
        DateTimeOffset? expectedUpdatedAt,
        ISender sender,
        IAdminPanelAccess adminAccess,
        IAuthorizationService authz,
        ICurrentEdition edition,
        ICurrentTenant tenant,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await RequireManageAsync(context, adminAccess, authz, edition, tenant, cancellationToken);
        return api.From(await sender.Send(new DeletePaymentMethodCommand(paymentMethodId, expectedUpdatedAt), cancellationToken));
    }
    // The platform panel gate only proves tenant#view. It must not authorize reference mutations.
    private static async Task RequireManageAsync(HttpContext context, IAdminPanelAccess adminAccess,
        IAuthorizationService authz, ICurrentEdition edition, ICurrentTenant tenant, CancellationToken ct)
    {
        var actor = await adminAccess.RequireAuthorizedAsync(context.Request, ct);
        var installation = edition.Current?.Edition;
        var current = tenant.Current;
        AuthorizationCallContext scope = installation switch
        {
            ToobaEdition.SingleStore when current is not null && current.Status == TenantStatus.Active
                && !string.IsNullOrWhiteSpace(current.TenantId.Value) => new() { Edition = ToobaEdition.SingleStore, TenantId = current.TenantId.Value },
            ToobaEdition.Marketplace when current is null => new() { Edition = ToobaEdition.Marketplace },
            _ => throw new SemanticException(new SemanticError(FoundationErrorCodes.AdminAuthorizationUnavailable)),
        };
        var decision = await authz.CanAsync(new AuthorizationCheck
        {
            Subject = AuthorizationSubject.ForUser(actor),
            Resource = new AuthorizationResource { Type = AuthorizationObjectTypes.Permission, Id = "payment.methods.manage" },
            Permission = AuthorizationRelations.Check,
            CallContext = scope,
        }, ct);
        if (decision.Kind != AuthorizationDecisionKind.Allow)
            throw new SemanticException(new SemanticError(decision.Kind == AuthorizationDecisionKind.Unavailable
                ? FoundationErrorCodes.AdminAuthorizationUnavailable : FoundationErrorCodes.AdminAuthorizationDenied));
    }
}

/// <summary>Admin create payload; code is required for creation.</summary>
public sealed record PaymentMethodCreateRequest(
    string? Code,
    string? Name,
    string? AccountingCode,
    string? MethodType,
    bool? IsActive,
    int? SortOrder,
    IReadOnlyList<PaymentMethodTranslationWrite>? Translations);

/// <summary>Admin update payload; code is intentionally not editable.</summary>
public sealed record PaymentMethodUpdateRequest(
    string? Name,
    string? AccountingCode,
    string? MethodType,
    bool? IsActive,
    int? SortOrder,
    IReadOnlyList<PaymentMethodTranslationWrite>? Translations,
    DateTimeOffset? ExpectedUpdatedAt);

/// <summary>Localized name transport item.</summary>
public sealed record PaymentMethodTranslationWrite(Guid LanguageId, string? Name);
