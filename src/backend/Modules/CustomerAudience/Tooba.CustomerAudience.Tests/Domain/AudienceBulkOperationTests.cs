using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Domain.Aggregates;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Domain;

public sealed class AudienceBulkOperationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);
    private static AudienceBulkIdentity Identity() => new(Guid.NewGuid(), new AudienceScope(null, "IR", null),
        Guid.NewGuid(), AudienceAssignmentAction.AddGroup, Guid.NewGuid(), 1, "query",
        new string('A', 64), 500_000);

    [Fact]
    public void Commit_returns_compact_stable_receipt_and_never_reopens()
    {
        var identity = Identity();
        var operation = AudienceBulkOperation.Prepare(identity, Now, Now.AddMinutes(10));
        operation.RequireIdentity(identity with { });
        var receipt = operation.Commit(1, 15_000, Now.AddMinutes(1));
        Assert.Equal(receipt, operation.ReadReceipt());
        Assert.Equal(identity.OperationId, receipt.OperationId);
        Assert.Equal(500_000, receipt.MatchedCount);
        Assert.Equal(15_000, receipt.ChangedCount);
        Assert.Equal(2L, operation.Revision);
        Assert.Throws<ContractOperationException>(() => operation.Commit(2, 1, Now.AddMinutes(2)));
        Assert.Throws<ContractOperationException>(() => operation.Cancel(2, Now.AddMinutes(2)));
        Assert.Throws<ContractOperationException>(() => operation.Expire(2, Now.AddMinutes(11)));
    }

    [Fact]
    public void Persisted_timestamp_precision_preserves_exact_receipt_and_deadline()
    {
        var offset = TimeSpan.FromHours(3);
        var raw = Now.AddTicks(7).ToOffset(offset);
        var operation = AudienceBulkOperation.Prepare(Identity(), raw, raw.AddMinutes(10));
        Assert.Equal(Now, operation.PreparedAt);
        Assert.Equal(Now.AddMinutes(10), operation.ExpiresAt);
        Assert.Equal(TimeSpan.Zero, operation.ExpiresAt.Offset);
        var finish = Now.AddMinutes(1).AddTicks(9).ToOffset(offset);
        var receipt = operation.Commit(1, 1, finish);
        Assert.Equal(Now.AddMinutes(1), receipt.CommittedAt);
        Assert.Equal(TimeSpan.Zero, receipt.CommittedAt.Offset);
        Assert.Equal(receipt, operation.ReadReceipt());
        var boundary = AudienceBulkOperation.Prepare(Identity(), raw, raw.AddMinutes(10));
        Assert.Throws<ContractOperationException>(() => boundary.Commit(1, 1, boundary.ExpiresAt));
        Assert.Equal(AudienceBulkOperationStatus.Prepared, boundary.Status);
        Assert.Throws<ContractOperationException>(() => AudienceBulkOperation.Prepare(Identity(), raw, raw.AddTicks(1)));
    }

    [Fact]
    public void Retry_requires_exact_scope_actor_payload_and_selection()
    {
        var identity = Identity();
        var operation = AudienceBulkOperation.Prepare(identity, Now, Now.AddMinutes(10));
        operation.RequireIdentity(identity with { });
        foreach (var changed in new[]
        {
            identity with { OperationId = Guid.NewGuid() },
            identity with { Actor = Guid.NewGuid() },
            identity with { Scope = identity.Scope with { Market = "US" } },
            identity with { Scope = identity.Scope with { SellerPartyId = Guid.NewGuid() } },
            identity with { Scope = new AudienceScope("tenant-b", "IR", null) },
            identity with { Action = AudienceAssignmentAction.RemoveGroup },
            identity with { ReferenceId = Guid.NewGuid() },
            identity with { TargetRevision = 2 },
            identity with { QueryFingerprint = "other" },
            identity with { SelectionFingerprint = new string('B', 64) },
            identity with { MatchedCount = 499_999 }
        }) Assert.Throws<ContractOperationException>(() => operation.RequireIdentity(changed));
        Assert.Equal(AudienceBulkOperationStatus.Prepared, operation.Status);
    }

    [Fact]
    public void Invalid_counts_versions_and_expiry_do_not_mutate()
    {
        var operation = AudienceBulkOperation.Prepare(Identity(), Now, Now.AddMinutes(10));
        Assert.Throws<ContractOperationException>(() => operation.Commit(0, 1, Now));
        Assert.Throws<ContractOperationException>(() => operation.Commit(1, -1, Now));
        Assert.Throws<ContractOperationException>(() => operation.Commit(1, 500_001, Now));
        Assert.Throws<ContractOperationException>(() => operation.Commit(1, 0, Now.AddMinutes(10)));
        Assert.Throws<ContractOperationException>(() => operation.Expire(1, Now.AddMinutes(9)));
        Assert.Equal(1L, operation.Revision);
        Assert.Null(operation.ChangedCount);
        Assert.Null(operation.FinishedAt);
        operation.Expire(1, Now.AddMinutes(10));
        Assert.Equal(AudienceBulkOperationStatus.Expired, operation.Status);
        Assert.Throws<ContractOperationException>(() => operation.ReadReceipt());
        Assert.Throws<ContractOperationException>(() => operation.Commit(2, 0, Now.AddMinutes(11)));
    }

    [Fact]
    public void Cancellation_is_terminal_and_zero_change_commit_is_valid()
    {
        var identity = Identity();
        var cancelled = AudienceBulkOperation.Prepare(identity, Now, Now.AddMinutes(10));
        cancelled.Cancel(1, Now);
        Assert.Equal(AudienceBulkOperationStatus.Cancelled, cancelled.Status);
        Assert.Throws<ContractOperationException>(() => cancelled.ReadReceipt());
        Assert.Throws<ContractOperationException>(() => cancelled.Commit(2, 0, Now));
        var noOp = AudienceBulkOperation.Prepare(identity with { OperationId = Guid.NewGuid() }, Now, Now.AddMinutes(10));
        Assert.Equal(0, noOp.Commit(1, 0, Now).ChangedCount);
    }

    [Fact]
    public void Cancellation_replay_preserves_original_terminal_state_and_requires_original_revision()
    {
        var operation = AudienceBulkOperation.Prepare(Identity(), Now, Now.AddMinutes(10));
        Assert.True(operation.CancelOrReplay(1, Now.AddMinutes(1)));
        var finished = operation.FinishedAt;
        Assert.False(operation.CancelOrReplay(1, Now.AddHours(1)));
        Assert.Equal(finished, operation.FinishedAt);
        Assert.Equal(2L, operation.Revision);
        Assert.Throws<ContractOperationException>(() => operation.CancelOrReplay(2, Now.AddHours(1)));
        var committed = AudienceBulkOperation.Prepare(Identity(), Now, Now.AddMinutes(10));
        var receipt = committed.Commit(1, 0, Now);
        Assert.Throws<ContractOperationException>(() => committed.CancelOrReplay(1, Now));
        Assert.Equal(receipt, committed.ReadReceipt());
        var expired = AudienceBulkOperation.Prepare(Identity(), Now, Now.AddMinutes(10));
        expired.Expire(1, Now.AddMinutes(10));
        Assert.Throws<ContractOperationException>(() => expired.CancelOrReplay(1, Now.AddMinutes(11)));
    }

    [Fact]
    public void Preparation_rejects_invalid_identity_and_accepts_clear_level_without_target()
    {
        var identity = Identity();
        foreach (var invalid in new[]
        {
            identity with { OperationId = Guid.Empty },
            identity with { Actor = Guid.Empty },
            identity with { MatchedCount = 0 },
            identity with { SelectionFingerprint = "bad" },
            identity with { QueryFingerprint = "" },
            identity with { ReferenceId = null },
            identity with { TargetRevision = 0 },
            identity with { Action = AudienceAssignmentAction.ClearLevel }
        }) Assert.Throws<ContractOperationException>(() => AudienceBulkOperation.Prepare(invalid, Now, Now.AddMinutes(10)));
        Assert.Throws<ContractOperationException>(() => AudienceBulkOperation.Prepare(identity, Now, Now));
        var clear = identity with { Action = AudienceAssignmentAction.ClearLevel, ReferenceId = null, TargetRevision = null };
        Assert.Equal(AudienceBulkOperationStatus.Prepared,
            AudienceBulkOperation.Prepare(clear, Now, Now.AddMinutes(10)).Status);
    }
}
