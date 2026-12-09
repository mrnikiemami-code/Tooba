using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks.Presentation;
using Tooba.CustomerAudience.Application.Commands.ApplyAudienceAssignments;
using Tooba.CustomerAudience.Application.Assignments.Queries;
using Tooba.CustomerAudience.Application.Commands.CreateAudienceMaster;
using Tooba.CustomerAudience.Application.Commands.ReactivateAudienceMaster;
using Tooba.CustomerAudience.Application.Commands.RenameAudienceMaster;
using Tooba.CustomerAudience.Application.Commands.RetireAudienceMaster;
using Tooba.CustomerAudience.Application.Queries.ListAudienceReferences;
using Tooba.CustomerAudience.Application.Queries.ReadAudienceAssignments;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Endpoints.Authorization;

namespace Tooba.CustomerAudience.Endpoints.Admin;

internal static class AudienceEndpoints
{
    internal static void Map(IEndpointRouteBuilder app, bool referencesOnly = false)
    {
        MapOwner(app.MapGroup("/v1/admin/customer-audience"), AudienceRouteOwner.Platform, referencesOnly);
        MapOwner(app.MapGroup("/v1/admin/customer-audience/seller/{sellerPartyId:guid}"), AudienceRouteOwner.AdminSeller, referencesOnly);
        MapOwner(app.MapGroup("/v1/seller/customer-audience"), AudienceRouteOwner.Seller, referencesOnly);
    }

    private static void MapOwner(RouteGroupBuilder group, AudienceRouteOwner owner, bool referencesOnly)
    {
        group.WithMetadata(new AudienceRouteAuthority(owner));
        group.MapGet("/references/{kind}", List);
        group.MapPost("/references/{kind}/resolve", Resolve);
        group.MapPost("/references/{kind}", Create);
        group.MapPut("/references/{kind}/{id:guid}/labels", Rename);
        group.MapPost("/references/{kind}/{id:guid}/retire", Retire);
        group.MapPost("/references/{kind}/{id:guid}/reactivate", Reactivate);
        if (referencesOnly) return;

        group.MapGet("/references/{kind}/{id:guid}/members", ListMembers);
        group.MapGet("/assignments/{customerUserId:guid}", ReadAssignments);
        group.MapPost("/assignments", Assign);
        // Prepared module routes; Host deliberately does not activate this module.
        AudienceBulkEndpoints.Map(group);
    }

    private static async Task<IResult> List(AudienceReferenceKind kind, bool? activeOnly, string? search,
        int? page, int? pageSize, ISender sender, AudienceAccess access, ApiResponseFactory api,
        HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.ReadMasters, token);
        return api.From(await sender.Send(new ListAudienceReferencesQuery(grant.Scope, kind,
            activeOnly ?? true, search, page ?? 1, pageSize ?? 20), token));
    }

    private static async Task<IResult> Resolve(AudienceReferenceKind kind, ResolveAudienceBody body,
        ISender sender, AudienceAccess access, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.ReadMasters, token);
        return api.From(await sender.Send(new ResolveAudienceReferencesQuery(grant.Scope, kind, body.Ids), token));
    }

    private static async Task<IResult> Create(AudienceReferenceKind kind, CreateAudienceBody body,
        ISender sender, AudienceAccess access, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.ManageMasters, token);
        return api.From(await sender.Send(new CreateAudienceMasterCommand(grant.Scope, kind, body.Code, body.Labels), token));
    }

    private static async Task<IResult> Rename(AudienceReferenceKind kind, Guid id, RenameAudienceBody body,
        ISender sender, AudienceAccess access, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.ManageMasters, token);
        return api.From(await sender.Send(new RenameAudienceMasterCommand(grant.Scope, kind, id, body.ExpectedRevision, body.Labels), token));
    }

    private static async Task<IResult> Retire(AudienceReferenceKind kind, Guid id, RetireAudienceBody body,
        ISender sender, AudienceAccess access, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.ManageMasters, token);
        return api.From(await sender.Send(new RetireAudienceMasterCommand(grant.Scope, kind, id, body.ExpectedRevision), token));
    }

    private static async Task<IResult> Reactivate(AudienceReferenceKind kind, Guid id, RetireAudienceBody body,
        ISender sender, AudienceAccess access, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.ManageMasters, token);
        return api.From(await sender.Send(new ReactivateAudienceMasterCommand(grant.Scope, kind, id, body.ExpectedRevision), token));
    }

    private static async Task<IResult> ListMembers(AudienceReferenceKind kind, Guid id, string? search, int? page, int? pageSize,
        ISender sender, AudienceAccess access, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.ReadAssignments, token);
        return api.From(await sender.Send(new ListAudienceMembersQuery(grant.Scope, kind, id, search, page ?? 1, pageSize ?? 20), token));
    }

    private static async Task<IResult> ReadAssignments(Guid customerUserId, bool? currentOnly, int? page, int? pageSize,
        ISender sender, AudienceAccess access, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.ReadAssignments, token);
        return api.From(await sender.Send(new ReadAudienceAssignmentsQuery(grant.Scope, customerUserId,
            currentOnly ?? true, page ?? 1, pageSize ?? 20), token));
    }

    private static async Task<IResult> Assign(ApplyAudienceBody body, ISender sender, AudienceAccess access,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.Assign, token);
        return api.From(await sender.Send(new ApplyAudienceAssignmentsCommand(grant.Scope, grant.Actor, body.Action,
            body.ReferenceId, body.Customers), token));
    }
}

/// <summary>Creation contains business values only; scope comes from the authorized route.</summary>
public sealed record CreateAudienceBody(string Code, IReadOnlyList<AudienceLabelValue> Labels);
/// <summary>Version-checked label replacement.</summary>
public sealed record RenameAudienceBody(long ExpectedRevision, IReadOnlyList<AudienceLabelValue> Labels);
/// <summary>Version-checked non-destructive retirement or reactivation.</summary>
public sealed record RetireAudienceBody(long ExpectedRevision);
/// <summary>Bounded explicit delta; actor and owner are never accepted from the body.</summary>
public sealed record ApplyAudienceBody(AudienceAssignmentAction Action, Guid? ReferenceId, IReadOnlyList<AudienceCustomerRevision> Customers);

/// <summary>Explicit bounded reference IDs; scope is obtained only from the authorized route.</summary>
public sealed record ResolveAudienceBody(IReadOnlyList<Guid> Ids);
