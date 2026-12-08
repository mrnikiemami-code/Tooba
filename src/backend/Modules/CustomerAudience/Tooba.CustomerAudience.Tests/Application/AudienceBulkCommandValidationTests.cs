using Tooba.BuildingBlocks.Grid;
using Tooba.CustomerAudience.Application.Assignments.Bulk;
using Tooba.CustomerAudience.Contracts.Dtos;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Application;

public sealed class AudienceBulkCommandValidationTests
{
    [Fact]
    public void All_commands_reject_invalid_identity_and_commit_cancel_require_revision()
    {
        var scope = new AudienceScope(null, "IR", null);
        var actor = Guid.NewGuid();
        var selection = new AudienceBulkSelection(Guid.NewGuid(), AudienceAssignmentAction.AddGroup,
            Guid.NewGuid(), new(500000, new string('A', 64), "query", 1));
        var filter = new GridQueryRequest(1, 20, null, [], []);
        var prepare = new PrepareAudienceBulkCommand(scope, actor, selection, filter);
        var commit = new CommitAudienceBulkCommand(scope, actor, selection, 1, filter);
        var cancel = new CancelAudienceBulkCommand(scope, actor, selection, 1);
        var p = new PrepareAudienceBulkCommandValidator();
        var c = new CommitAudienceBulkCommandValidator();
        var x = new CancelAudienceBulkCommandValidator();
        Assert.True(p.Validate(prepare).IsValid);
        Assert.True(c.Validate(commit).IsValid);
        Assert.True(x.Validate(cancel).IsValid);
        Assert.False(p.Validate(prepare with { Actor = Guid.Empty }).IsValid);
        Assert.False(c.Validate(commit with { ExpectedRevision = 0 }).IsValid);
        Assert.False(x.Validate(cancel with { ExpectedRevision = -1 }).IsValid);
        Assert.False(p.Validate(prepare with { Filter = null! }).IsValid);
        Assert.False(c.Validate(commit with { Filter = null! }).IsValid);
        foreach (var invalid in new[] { selection with { OperationId = Guid.Empty },
            selection with { Preview = selection.Preview with { MatchedCount = 0 } },
            selection with { Preview = selection.Preview with { SelectionFingerprint = "bad" } },
            selection with { Preview = selection.Preview with { QueryFingerprint = "" } },
            selection with { ReferenceId = null }, selection with { Preview = null! } })
        {
            Assert.False(p.Validate(prepare with { Selection = invalid }).IsValid);
            Assert.False(c.Validate(commit with { Selection = invalid }).IsValid);
            Assert.False(x.Validate(cancel with { Selection = invalid }).IsValid);
        }
        var clear = selection with { Action = AudienceAssignmentAction.ClearLevel, ReferenceId = null,
            Preview = selection.Preview with { TargetRevision = null } };
        Assert.True(p.Validate(prepare with { Selection = clear }).IsValid);
    }
}
