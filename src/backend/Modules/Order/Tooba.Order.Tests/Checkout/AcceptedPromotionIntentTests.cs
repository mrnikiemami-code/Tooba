using Tooba.Order.Domain.Checkout;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class AcceptedPromotionIntentTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-29T07:00:00Z");

    private static AcceptedPromotionIntent Create() => AcceptedPromotionIntent.Create(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        3, 2, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "tenant/store/market", "sha256:accepted-plan", 7,
        """{"gift":"server-accepted","payment":"server-accepted"}""", Now);

    [Fact]
    public void Accepted_identity_and_selection_are_created_as_one_owner_record()
    {
        var intent = Create();
        Assert.Equal("Accepted", intent.Status);
        Assert.Equal(3, intent.CartVersion);
        Assert.Equal(2, intent.IntentSchemaVersion);
        Assert.NotEqual(Guid.Empty, intent.ActorUserId);
        Assert.Equal(7, intent.PolicyVersion);
        Assert.Contains("server-accepted", intent.AcceptedSelectionsJson);
        Assert.Null(intent.PromotionReserveReceiptJson);
        Assert.Null(intent.PromotionReleaseReceiptJson);
    }

    [Fact]
    public void Reserve_receipt_can_only_follow_pending_and_is_durable_on_same_intent()
    {
        var intent = Create();
        intent.MarkReservePending(Now.AddSeconds(1));
        intent.RecordReservedReceipt("""{"operation":"same-operation","status":"Reserved"}""", Now.AddSeconds(2));

        Assert.Equal("Reserved", intent.Status);
        Assert.Contains("same-operation", intent.PromotionReserveReceiptJson);
    }

    [Fact]
    public void Cannot_mark_reserved_without_pending()
    {
        var intent = Create();
        Assert.Throws<Tooba.BuildingBlocks.ContractOperationException>(
            () => intent.RecordReservedReceipt("""{"status":"Reserved"}""", Now));
    }

    [Fact]
    public void Compensation_is_explicit_and_terminal_release_cannot_be_reopened()
    {
        var intent = Create();
        intent.MarkReservePending(Now.AddSeconds(1));
        intent.RecordReservedReceipt("""{"operation":"same-operation","status":"Reserved"}""", Now.AddSeconds(1).AddMilliseconds(1));
        intent.MarkCompensationPending("order.persist.failed", Now.AddSeconds(2));
        intent.MarkReleased("""{"status":"Released"}""", Now.AddSeconds(3));

        Assert.Equal("Released", intent.Status);
        Assert.Contains("same-operation", intent.PromotionReserveReceiptJson);
        Assert.Contains("Released", intent.PromotionReleaseReceiptJson);
        Assert.Throws<Tooba.BuildingBlocks.ContractOperationException>(
            () => intent.MarkCompensationPending("retry", Now.AddSeconds(4)));
    }

    [Fact]
    public void Malformed_or_non_object_json_is_rejected_for_plan_and_both_receipts()
    {
        Assert.Throws<Tooba.BuildingBlocks.ContractOperationException>(() =>
            AcceptedPromotionIntent.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                Guid.NewGuid(), Guid.NewGuid(), 1, 1, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                "scope", "fingerprint", 1, "not-json", Now));

        var intent = Create();
        intent.MarkReservePending(Now.AddSeconds(1));
        Assert.Throws<Tooba.BuildingBlocks.ContractOperationException>(() =>
            intent.RecordReservedReceipt("[]", Now.AddSeconds(2)));
        intent.RecordReservedReceipt("""{"status":"Reserved"}""", Now.AddSeconds(2));
        intent.MarkCompensationPending("order.failed", Now.AddSeconds(3));
        Assert.Throws<Tooba.BuildingBlocks.ContractOperationException>(() =>
            intent.MarkReleased("not-json", Now.AddSeconds(4)));
    }

    [Fact]
    public void Lifecycle_timestamps_cannot_move_backwards()
    {
        var intent = Create();
        Assert.Throws<Tooba.BuildingBlocks.ContractOperationException>(
            () => intent.MarkReservePending(Now.AddTicks(-1)));
        intent.MarkReservePending(Now.AddSeconds(1));
        Assert.Throws<Tooba.BuildingBlocks.ContractOperationException>(
            () => intent.RecordReservedReceipt("""{"status":"Reserved"}""", Now));
    }

    [Fact]
    public void Missing_authenticated_actor_is_rejected()
    {
        Assert.Throws<Tooba.BuildingBlocks.ContractOperationException>(() =>
            AcceptedPromotionIntent.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                Guid.NewGuid(), Guid.NewGuid(), 1, 1, Guid.NewGuid(), Guid.Empty, Guid.NewGuid(),
                "scope", "fingerprint", 1, "{}", Now));
    }

    [Fact]
    public void Invalid_owner_identity_or_plan_is_rejected()
    {
        Assert.Throws<Tooba.BuildingBlocks.ContractOperationException>(() =>
            AcceptedPromotionIntent.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                Guid.NewGuid(), Guid.NewGuid(), 0, 1, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                "scope", "fingerprint", 1, "{}", Now));
    }

    [Fact]
    public void Durable_rejection_is_terminal_and_unknown_pending_cannot_compensate()
    {
        var intent = Create();
        intent.MarkReservePending(Now.AddSeconds(1));
        Assert.Throws<Tooba.BuildingBlocks.ContractOperationException>(() =>
            intent.MarkCompensationPending("unknown", Now.AddSeconds(2)));
        intent.RecordRejectedReceipt("""{"rejectionCode":"fixture-rejection"}""", "fixture-rejection", Now.AddSeconds(2));
        Assert.Equal("Rejected", intent.Status);
        Assert.Equal("fixture-rejection", intent.LastFailureCode);
        Assert.NotNull(intent.PromotionReserveReceiptJson);
        Assert.Throws<Tooba.BuildingBlocks.ContractOperationException>(() =>
            intent.MarkReservePending(Now.AddSeconds(3)));
    }
}
