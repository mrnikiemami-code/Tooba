using Tooba.CustomerAudience.Application.Commands.ApplyAudienceAssignments;
using Tooba.CustomerAudience.Application.Assignments.Queries;
using Tooba.CustomerAudience.Application.Queries.ReadAudienceAssignments;
using Tooba.CustomerAudience.Application.Assignments.Validation;
using Tooba.CustomerAudience.Application.Commands.CreateAudienceMaster;
using Tooba.CustomerAudience.Application.Commands.RenameAudienceMaster;
using Tooba.CustomerAudience.Application.Commands.RetireAudienceMaster;
using Tooba.CustomerAudience.Application.Queries.ListAudienceReferences;
using Tooba.CustomerAudience.Application.Masters.Validation;
using Tooba.CustomerAudience.Contracts.Dtos;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Application;

public sealed class AudienceRequestValidationTests
{
    private static readonly AudienceScope Scope = new(null, "IR", null);
    private static readonly AudienceLabelValue Label = new(Guid.NewGuid(), "Gold");
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Reference = Guid.NewGuid();

    [Fact]
    public void Master_requests_validate_shape_revision_and_registry_ids_before_storage()
    {
        var create = new CreateAudienceMasterCommand(Scope, AudienceReferenceKind.MembershipLevel, "GOLD", [Label]);
        var v = new CreateAudienceMasterCommandValidator();
        Assert.True(v.Validate(create).IsValid);
        Assert.False(v.Validate(create with { Labels = [Label, Label] }).IsValid);
        Assert.False(v.Validate(create with { Labels = [new(Guid.Empty, "Gold")] }).IsValid);
        Assert.False(v.Validate(create with { Kind = (AudienceReferenceKind)99 }).IsValid);
        Assert.False(v.Validate(create with { Scope = Scope with { Market = "" } }).IsValid);
        Assert.False(v.Validate(create with { Code = "invalid code" }).IsValid);
        var rename = new RenameAudienceMasterCommand(Scope, create.Kind, Reference, 1, [Label]);
        Assert.True(new RenameAudienceMasterCommandValidator().Validate(rename).IsValid);
        Assert.False(new RenameAudienceMasterCommandValidator().Validate(rename with { ExpectedRevision = 0 }).IsValid);
        var retire = new RetireAudienceMasterCommand(Scope, create.Kind, Reference, 1);
        Assert.True(new RetireAudienceMasterCommandValidator().Validate(retire).IsValid);
        Assert.False(new RetireAudienceMasterCommandValidator().Validate(retire with { Id = Guid.Empty }).IsValid);
    }

    [Fact]
    public void Explicit_assignment_requires_exact_nonduplicate_bounded_delta()
    {
        var delta = Enumerable.Range(0, 200).Select(_ => new AudienceCustomerRevision(Guid.NewGuid(), 0)).ToArray();
        var command = new ApplyAudienceAssignmentsCommand(Scope, Actor, AudienceAssignmentAction.SetLevel, Reference, delta);
        var v = new ApplyAudienceAssignmentsCommandValidator();
        Assert.True(v.Validate(command).IsValid);
        Assert.False(v.Validate(command with { Customers = [..delta, new(Guid.NewGuid(), 0)] }).IsValid);
        Assert.False(v.Validate(command with { Customers = [delta[0], delta[0]] }).IsValid);
        Assert.False(v.Validate(command with { Customers = [new(Guid.NewGuid(), -1)] }).IsValid);
        Assert.False(v.Validate(command with { Actor = Guid.Empty }).IsValid);
        Assert.False(v.Validate(command with { ReferenceId = null }).IsValid);
        Assert.False(v.Validate(command with { Action = AudienceAssignmentAction.ClearLevel }).IsValid);
        Assert.True(v.Validate(command with { Action = AudienceAssignmentAction.ClearLevel, ReferenceId = null }).IsValid);
    }

    [Fact]
    public void Both_read_requests_enforce_twenty_row_limit()
    {
        var master = new ListAudienceReferencesQuery(Scope, AudienceReferenceKind.CustomerGroup, true, null, 1, 20);
        var history = new ReadAudienceAssignmentsQuery(Scope, Guid.NewGuid(), true, 1, 20);
        Assert.True(new ListAudienceReferencesQueryValidator().Validate(master).IsValid);
        Assert.False(new ListAudienceReferencesQueryValidator().Validate(master with { PageSize = 21 }).IsValid);
        Assert.True(new ReadAudienceAssignmentsQueryValidator().Validate(history).IsValid);
        Assert.False(new ReadAudienceAssignmentsQueryValidator().Validate(history with { PageSize = 21 }).IsValid);
    }
    [Fact]
    public void Reference_members_query_requires_typed_reference_and_bounded_page()
    {
        var query = new ListAudienceMembersQuery(Scope, AudienceReferenceKind.CustomerGroup, Reference, null, 1, 20);
        var validator = new ListAudienceMembersQueryValidator();
        Assert.True(validator.Validate(query).IsValid);
        Assert.True(validator.Validate(query with { Kind = AudienceReferenceKind.MembershipLevel, Search = "محمد" }).IsValid);
        Assert.False(validator.Validate(query with { Kind = (AudienceReferenceKind)99 }).IsValid);
        Assert.False(validator.Validate(query with { ReferenceId = Guid.Empty }).IsValid);
        Assert.False(validator.Validate(query with { PageSize = 21 }).IsValid);
        Assert.False(validator.Validate(query with { Page = 0 }).IsValid);
        Assert.False(validator.Validate(query with { Search = new string('a', 129) }).IsValid);
        Assert.False(validator.Validate(query with { Scope = Scope with { Market = "" } }).IsValid);
    }
}
