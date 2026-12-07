using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.CustomerAudience.Application.Composition;
using Tooba.CustomerAudience.Application.Ports;
using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Application.Commands.CreateAudienceMaster;

/// <summary>فرمان داخلی مرجع با محدوده مجاز سرور.</summary>
public sealed record CreateAudienceMasterCommand(AudienceScope Scope, AudienceReferenceKind Kind, string Code, IReadOnlyList<AudienceLabelValue> Labels) : IRequest<Result<AudienceReference>>;

/// <summary>اجرای فرمان از طریق درگاه مالک.</summary>
public sealed class CreateAudienceMasterCommandHandler(IAudienceMasterStore store) : IRequestHandler<CreateAudienceMasterCommand, Result<AudienceReference>>
{
    /// <inheritdoc />
    public Task<Result<AudienceReference>> Handle(CreateAudienceMasterCommand r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => store.CreateAsync(r.Scope, r.Kind, r.Code, r.Labels, token));
}
