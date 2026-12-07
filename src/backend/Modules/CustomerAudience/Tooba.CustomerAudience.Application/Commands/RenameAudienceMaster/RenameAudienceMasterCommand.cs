using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.CustomerAudience.Application.Composition;
using Tooba.CustomerAudience.Application.Ports;
using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Application.Commands.RenameAudienceMaster;

/// <summary>فرمان داخلی مرجع با محدوده مجاز سرور.</summary>
public sealed record RenameAudienceMasterCommand(AudienceScope Scope, AudienceReferenceKind Kind, Guid Id, long ExpectedRevision, IReadOnlyList<AudienceLabelValue> Labels) : IRequest<Result<AudienceReference>>;

/// <summary>اجرای فرمان از طریق درگاه مالک.</summary>
public sealed class RenameAudienceMasterCommandHandler(IAudienceMasterStore store) : IRequestHandler<RenameAudienceMasterCommand, Result<AudienceReference>>
{
    /// <inheritdoc />
    public Task<Result<AudienceReference>> Handle(RenameAudienceMasterCommand r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => store.RenameAsync(r.Scope, r.Kind, r.Id, r.ExpectedRevision, r.Labels, token));
}
