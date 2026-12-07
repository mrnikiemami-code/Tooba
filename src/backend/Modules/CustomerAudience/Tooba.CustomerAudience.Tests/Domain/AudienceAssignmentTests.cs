using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Domain.Aggregates;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Domain;

public sealed class AudienceAssignmentTests
{
    private static readonly AudienceScope Scope = new("tenant-1", "IR", null);
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static AudienceMaster Master(AudienceReferenceKind kind, AudienceScope? scope = null) =>
        AudienceMaster.Create(Guid.NewGuid(), scope ?? Scope, kind, "A", [new(Guid.NewGuid(), "A")], Now);

    [Fact]
    public void Customer_revision_serializes_level_and_group_changes()
    {
        var state = AudienceCustomerState.Create(Scope, Guid.NewGuid());
        Assert.Equal(0L, state.Revision);
        state.Advance(0);
        Assert.Equal(1L, state.Revision);
        Assert.Equal(CustomerAudienceErrorCodes.Conflict,
            Assert.Throws<ContractOperationException>(() => state.Advance(0)).Code);
    }

    [Fact]
    public void Period_history_retains_start_actor_reference_and_end_actor()
    {
        var customer = AudienceCustomerState.Create(Scope, Guid.NewGuid());
        var reference = Master(AudienceReferenceKind.MembershipLevel);
        var actor = Guid.NewGuid();
        var endActor = Guid.NewGuid();
        var period = AudienceAssignmentPeriod.Start(Guid.NewGuid(), customer, reference, actor, Now);
        period.End(endActor, Now.AddDays(1));
        Assert.Equal(reference.Id, period.ReferenceId);
        Assert.Equal(actor, period.AssignedBy);
        Assert.Equal(endActor, period.EndedBy);
        Assert.Equal(Now, period.From);
        Assert.Equal(Now.AddDays(1), period.To);
        Assert.Throws<ContractOperationException>(() => period.End(endActor, Now.AddDays(2)));
    }

    [Fact]
    public void Cannot_start_retired_or_cross_owner_reference()
    {
        var customer = AudienceCustomerState.Create(Scope, Guid.NewGuid());
        var foreign = Master(AudienceReferenceKind.CustomerGroup, Scope with { Market = "US" });
        Assert.Equal(CustomerAudienceErrorCodes.Missing, Assert.Throws<ContractOperationException>(() =>
            AudienceAssignmentPeriod.Start(Guid.NewGuid(), customer, foreign, Guid.NewGuid(), Now)).Code);
        var retired = Master(AudienceReferenceKind.CustomerGroup);
        retired.Retire(1, Now);
        Assert.Equal(CustomerAudienceErrorCodes.Retired, Assert.Throws<ContractOperationException>(() =>
            AudienceAssignmentPeriod.Start(Guid.NewGuid(), customer, retired, Guid.NewGuid(), Now)).Code);
    }
}
