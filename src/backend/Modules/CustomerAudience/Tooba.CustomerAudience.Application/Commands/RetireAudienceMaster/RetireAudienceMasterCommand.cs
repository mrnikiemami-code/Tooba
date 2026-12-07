using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.CustomerAudience.Application.Composition;
using Tooba.CustomerAudience.Application.Ports;
using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Application.Commands.RetireAudienceMaster;

/// <summary>فرمان داخلی مرجع با محدوده مجاز سرور.</summary>
public sealed record RetireAudienceMasterCommand(AudienceScope Scope, AudienceReferenceKind Kind, Guid Id, long ExpectedRevision) : IRequest<Result<AudienceReference>>;

/// <summary>اجرای فرمان از طریق درگاه مالک.</summary>
public sealed class RetireAudienceMasterCommandHandler(IAudienceMasterStore store) : IRequestHandler<RetireAudienceMasterCommand, Result<AudienceReference>>
{
    /// <inheritdoc />
    public Task<Result<AudienceReference>> Handle(RetireAudienceMasterCommand r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => store.RetireAsync(r.Scope, r.Kind, r.Id, r.ExpectedRevision, token));
}
