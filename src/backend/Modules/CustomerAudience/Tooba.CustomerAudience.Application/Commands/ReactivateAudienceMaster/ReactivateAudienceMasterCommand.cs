using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.CustomerAudience.Application.Composition;
using Tooba.CustomerAudience.Application.Ports;
using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Application.Commands.ReactivateAudienceMaster;

/// <summary>فرمان داخلی فعال‌سازی دوباره مرجع با محدوده مجاز سرور.</summary>
public sealed record ReactivateAudienceMasterCommand(AudienceScope Scope, AudienceReferenceKind Kind, Guid Id, long ExpectedRevision) : IRequest<Result<AudienceReference>>;

/// <summary>اجرای فرمان از طریق درگاه مالک.</summary>
public sealed class ReactivateAudienceMasterCommandHandler(IAudienceMasterStore store) : IRequestHandler<ReactivateAudienceMasterCommand, Result<AudienceReference>>
{
    /// <inheritdoc />
    public Task<Result<AudienceReference>> Handle(ReactivateAudienceMasterCommand r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => store.ReactivateAsync(r.Scope, r.Kind, r.Id, r.ExpectedRevision, token));
}
