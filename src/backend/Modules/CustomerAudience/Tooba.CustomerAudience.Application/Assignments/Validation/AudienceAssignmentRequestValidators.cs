using FluentValidation;
using Tooba.CustomerAudience.Application.Assignments.Queries;
using Tooba.CustomerAudience.Application.Commands.ApplyAudienceAssignments;
using Tooba.CustomerAudience.Application.Queries.ReadAudienceAssignments;
using Tooba.CustomerAudience.Application.Validation;
using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Application.Assignments.Validation;

public sealed class ApplyAudienceAssignmentsCommandValidator : AudienceRequestValidator<ApplyAudienceAssignmentsCommand>
{
    public ApplyAudienceAssignmentsCommandValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Actor).NotEmpty().WithErrorCode(InvalidInput);
        RuleFor(x => x.Action).IsInEnum().WithErrorCode(InvalidInput);
        RuleFor(x => x).Must(x => x.Action == AudienceAssignmentAction.ClearLevel ? x.ReferenceId is null
            : x.ReferenceId is { } id && id != Guid.Empty).WithErrorCode(InvalidInput);
        RuleFor(x => x.Customers).Must(items => items is { Count: >= 1 and <= 200 }
            && items.All(x => x is not null && x.CustomerUserId != Guid.Empty && x.Revision >= 0)
            && items.Select(x => x.CustomerUserId).Distinct().Count() == items.Count).WithErrorCode(InvalidInput);
    }
}

public sealed class ReadAudienceAssignmentsQueryValidator : AudienceRequestValidator<ReadAudienceAssignmentsQuery>
{
    public ReadAudienceAssignmentsQueryValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.CustomerUserId).NotEmpty().WithErrorCode(InvalidInput);
        RuleFor(x => x.Page).InclusiveBetween(1, 100000).WithErrorCode(InvalidInput);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 20).WithErrorCode(InvalidInput);
    }
}

public sealed class ListAudienceMembersQueryValidator : AudienceRequestValidator<ListAudienceMembersQuery>
{
    public ListAudienceMembersQueryValidator()
    {
        RuleFor(x => x.Scope).Must(ValidScope).WithErrorCode(InvalidInput);
        RuleFor(x => x.Kind).Must(ValidKind).WithErrorCode(InvalidInput);
        RuleFor(x => x.ReferenceId).NotEmpty().WithErrorCode(InvalidInput);
        RuleFor(x => x.Search).MaximumLength(128).WithErrorCode(InvalidInput);
        RuleFor(x => x.Page).InclusiveBetween(1, 100000).WithErrorCode(InvalidInput);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 20).WithErrorCode(InvalidInput);
    }
}
