using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.CustomerAudience.Application.Composition;
using Tooba.CustomerAudience.Application.Ports;
using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Application.Commands.ApplyAudienceAssignments;

/// <summary>فرمان تغییر گروهی سطح یا گروه، فقط از مرز مجاز.</summary>
public sealed record ApplyAudienceAssignmentsCommand(AudienceScope Scope, Guid Actor, AudienceAssignmentAction Action,
    Guid? ReferenceId, IReadOnlyList<AudienceCustomerRevision> Customers) : IRequest<Result<AudienceAssignmentReceipt>>;

/// <summary>اجرای تراکنش محدود از درگاه مالک.</summary>
public sealed class ApplyAudienceAssignmentsCommandHandler(IAudienceAssignmentStore store)
    : IRequestHandler<ApplyAudienceAssignmentsCommand, Result<AudienceAssignmentReceipt>>
{
    /// <inheritdoc />
    public Task<Result<AudienceAssignmentReceipt>> Handle(ApplyAudienceAssignmentsCommand r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => store.ApplyAsync(r.Scope, r.Actor, r.Action, r.ReferenceId, r.Customers, token));
}
