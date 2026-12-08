using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.CustomerAudience.Application.Assignments.Bulk;
using Tooba.CustomerAudience.Contracts.Dtos;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Application;

public sealed class AudienceBulkPreviewTests
{
    private static readonly AudienceScope Scope = new(null, "IR", null);
    private static readonly Guid Actor = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Reference = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly byte[] Tail = new byte[8];

    private static AudienceBulkPreview Run(int count, long revision = 0, AudienceScope? scope = null,
        Guid? actor = null, long masterRevision = 1, string query = "FILTER", AudienceAssignmentAction action = AudienceAssignmentAction.AddGroup,
        Guid? reference = null)
    {
        using var hash = new AudienceBulkFingerprint(scope ?? Scope, actor ?? Actor, action, reference ?? Reference, masterRevision, query);
        for (var i = 1; i <= count; i++)
            hash.Append(new Guid(i, 0, 0, Tail), i == 1 ? revision : 0);
        return hash.Complete();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15000)]
    [InlineData(500000)]
    public void Fingerprint_is_repeatable_and_has_constant_size(int count)
    {
        var result = Run(count);
        Assert.Equal(count, result.MatchedCount);
        Assert.Equal(64, result.SelectionFingerprint.Length);
        Assert.Equal(result, Run(count));
    }

    [Fact]
    public void Every_operation_boundary_changes_the_fingerprint()
    {
        var baseline = Run(3).SelectionFingerprint;
        foreach (var different in new[] { Run(2), Run(3, revision: 1), Run(3, scope: Scope with { Market = "US" }),
            Run(3, scope: Scope with { TenantId = "tenant" }), Run(3, scope: Scope with { SellerPartyId = Reference }),
            Run(3, actor: Reference), Run(3, masterRevision: 2), Run(3, query: "OTHER"),
            Run(3, action: AudienceAssignmentAction.RemoveGroup), Run(3, reference: Actor) })
            Assert.NotEqual(baseline, different.SelectionFingerprint);
        using var sameCount = new AudienceBulkFingerprint(Scope, Actor, AudienceAssignmentAction.AddGroup, Reference, 1, "FILTER");
        foreach (var i in new[] { 1, 2, 4 }) sameCount.Append(new Guid(i, 0, 0, Tail), 0);
        Assert.NotEqual(baseline, sameCount.Complete().SelectionFingerprint);
    }

    [Fact]
    public void Rejects_invalid_duplicates_and_descending_ids_even_across_batches()
    {
        using var hash = new AudienceBulkFingerprint(Scope, Actor, AudienceAssignmentAction.AddGroup, Reference, 1, "FILTER");
        Assert.Throws<ContractOperationException>(() => hash.Append(Guid.Empty, 0));
        Assert.Throws<ContractOperationException>(() => hash.Append(Actor, -1));
        Assert.Throws<ContractOperationException>(() => hash.Append(Actor, long.MaxValue));
        hash.Append(Reference, 0);
        Assert.Throws<ContractOperationException>(() => hash.Append(Reference, 0));
        Assert.Throws<ContractOperationException>(() => hash.Append(Actor, 0));
        Assert.Equal(1, hash.Complete().MatchedCount);
        Assert.Throws<InvalidOperationException>(() => hash.Complete());
    }

    [Fact]
    public void Request_validator_rejects_invalid_actor_target_and_filter()
    {
        var query = new PreviewAudienceBulkAssignmentQuery(Scope, Actor, AudienceAssignmentAction.AddGroup, Reference,
            new GridQueryRequest(1, 20, null, [], []));
        var validator = new PreviewAudienceBulkAssignmentQueryValidator();
        Assert.True(validator.Validate(query).IsValid);
        Assert.False(validator.Validate(query with { Actor = Guid.Empty }).IsValid);
        Assert.False(validator.Validate(query with { ReferenceId = null }).IsValid);
        Assert.False(validator.Validate(query with { Filter = null! }).IsValid);
        Assert.False(validator.Validate(query with { Action = (AudienceAssignmentAction)99 }).IsValid);
        Assert.False(validator.Validate(query with { Scope = Scope with { Market = "" } }).IsValid);
        Assert.True(validator.Validate(query with { Action = AudienceAssignmentAction.ClearLevel, ReferenceId = null }).IsValid);
    }
}
