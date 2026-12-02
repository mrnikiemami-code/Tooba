using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.AccessControl.Application.Composition;

using Tooba.AccessControl.Application.Ports;
using Tooba.AccessControl.Application.Models;
using Tooba.AccessControl.Application.Validation;
using Tooba.AccessControl.Contracts.Enums;
using Tooba.AccessControl.Contracts.Errors;
using Tooba.AccessControl.Application.Permissions;
namespace Tooba.AccessControl.Application.Bootstrap.Commands;

/// <summary>
/// فرمان اطمینان از bootstrap دسترسی: نقش سیستمی پلتفرم را برای Actor پنل مدیر تضمین می‌کند.
/// </summary>
/// <param name="ActorUserId">شناسهٔ Actor مجاز پنل مدیر (از لایهٔ مجوز، معتبر).</param>
/// <param name="TenantId">شناسهٔ Tenant جاری در صورت وجود.</param>
public sealed record EnsureAccessControlBootstrapCommand(
    Guid ActorUserId,
    string? TenantId) : IRequest<Result>;

/// <summary>Handler فرمان bootstrap دسترسی.</summary>
public sealed class EnsureAccessControlBootstrapHandler : IRequestHandler<EnsureAccessControlBootstrapCommand, Result>
{
    private readonly IAccessControlDirectory _directory;

    /// <summary>سازنده.</summary>
    /// <param name="directory">دایرکتوری دسترسی.</param>
    public EnsureAccessControlBootstrapHandler(IAccessControlDirectory directory) => _directory = directory;

    /// <inheritdoc />
    public Task<Result> Handle(EnsureAccessControlBootstrapCommand request, CancellationToken cancellationToken)
        => AccessControlOperation.ExecuteAsync(async () =>
        {
            var owner = new AccessOwnerScope(AccessOwnerScopeKind.Platform, null, request.TenantId);
            // The HTTP bootstrap may reconcile an EXISTING system administrator only.
            // First administrator commissioning is a trusted deployment/seed operation, not self-enrollment.
            var roles = await _directory.ListRolesAsync(owner, includeArchived: false, cancellationToken);
            var assignments = await _directory.ListAssignmentsAsync(owner, request.ActorUserId, cancellationToken);
            var isExistingAdmin = roles.Any(role =>
                role.IsSystem && !role.IsArchived && role.Code == "platform-admin" &&
                assignments.Any(assignment => assignment.RoleId == role.Id && assignment.UserId == request.ActorUserId));
            if (!isExistingAdmin)
            {
                throw new AccessControlException(AccessControlErrorCodes.CapabilityDenied);
            }

            // Never pass the caller as a bootstrap assignee: even a concurrent revocation must not re-grant the role.
            await _directory.EnsureBootstrapAsync(null, Array.Empty<Guid>(), request.TenantId, cancellationToken);
            await _directory.SyncUserCapabilityTuplesAsync(request.ActorUserId, owner, cancellationToken);
        });
}
