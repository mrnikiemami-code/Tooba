using FluentValidation;
using Tooba.CustomerAudience.Application.Commands.CreateAudienceMaster;
using Tooba.CustomerAudience.Application.Commands.ReactivateAudienceMaster;
using Tooba.CustomerAudience.Application.Commands.RenameAudienceMaster;
using Tooba.CustomerAudience.Application.Commands.RetireAudienceMaster;
using Tooba.CustomerAudience.Application.Queries.ListAudienceReferences;
using Tooba.CustomerAudience.Application.Validation;

namespace Tooba.CustomerAudience.Application.Masters.Validation;

public sealed class CreateAudienceMasterCommandValidator : AudienceRequestValidator<CreateAudienceMasterCommand>
{
    public CreateAudienceMasterCommandValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Kind).Must(ValidKind).WithErrorCode(InvalidInput);
        RuleFor(x => x.Code).Must(s => s is not null && s.Trim().Length is >= 1 and <= 64
            && s.Trim().ToUpperInvariant().All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-')).WithErrorCode(InvalidInput);
        RuleFor(x => x.Labels).Must(ValidLabels).WithErrorCode(InvalidInput);
    }
}

public sealed class RenameAudienceMasterCommandValidator : AudienceRequestValidator<RenameAudienceMasterCommand>
{
    public RenameAudienceMasterCommandValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Kind).Must(ValidKind).WithErrorCode(InvalidInput);
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0).WithErrorCode(InvalidInput);
        RuleFor(x => x.Labels).Must(ValidLabels).WithErrorCode(InvalidInput);
    }
}

public sealed class RetireAudienceMasterCommandValidator : AudienceRequestValidator<RetireAudienceMasterCommand>
{
    public RetireAudienceMasterCommandValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Kind).Must(ValidKind).WithErrorCode(InvalidInput);
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0).WithErrorCode(InvalidInput);
    }
}

public sealed class ReactivateAudienceMasterCommandValidator : AudienceRequestValidator<ReactivateAudienceMasterCommand>
{
    public ReactivateAudienceMasterCommandValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Kind).Must(ValidKind).WithErrorCode(InvalidInput);
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(InvalidInput);
        RuleFor(x => x.ExpectedRevision).GreaterThan(0).WithErrorCode(InvalidInput);
    }
}

public sealed class ListAudienceReferencesQueryValidator : AudienceRequestValidator<ListAudienceReferencesQuery>
{
    public ListAudienceReferencesQueryValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Kind).Must(ValidKind).WithErrorCode(InvalidInput);
        RuleFor(x => x.Search).MaximumLength(128).WithErrorCode(InvalidInput);
        RuleFor(x => x.Page).InclusiveBetween(1, 100000).WithErrorCode(InvalidInput);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 20).WithErrorCode(InvalidInput);
    }
}
