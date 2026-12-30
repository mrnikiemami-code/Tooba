using System.Numerics;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    [Fact]
    public void Claim_balance_cap_reduction_and_numeric38_never_reset_lifetime_counters()
    {
        var identity = new CampaignSelectedMovementIdentity(CampaignSelectedMovementKind.LifetimeBudget, Id(900), "IRR");
        var bucket = new CampaignClaimBucketBalance(CampaignCapacityBucketKey.Create(identity)!, identity, 0, "limited", 100, 30, 60, 9);
        Assert.True(CampaignClaimLifecycle.TryAvailable(bucket, out var available));
        Assert.Equal(10L, available);
        Assert.True(CampaignClaimLifecycle.TryAvailable(bucket with { EffectiveLimitUnits = 50 }, out available));
        Assert.Equal(0L, available);
        Assert.False(CampaignClaimLifecycle.TryAvailable(bucket with { EffectiveLimitUnits = null }, out _));
        Assert.False(CampaignClaimLifecycle.TryAvailable(bucket with { Reserved = -1 }, out _));
        var huge = BigInteger.Pow(10, 38) - 1;
        Assert.True(CampaignClaimLifecycle.TryAvailable(bucket with { LimitMode = "unlimited", EffectiveLimitUnits = null,
            Consumed = huge }, out available));
        Assert.Null(available);
        Assert.False(CampaignClaimLifecycle.TryAvailable(bucket with { Consumed = huge + 1 }, out _));
        Assert.True(CampaignClaimLifecycle.TryAvailable(bucket with { EffectiveLimitUnits = 0, Consumed = huge }, out available));
        Assert.Equal(0L, available);
    }

    [Fact]
    public void New_capacity_hold_leaves_numeric_and_version_space_for_every_terminal()
    {
        var identity = new CampaignSelectedMovementIdentity(CampaignSelectedMovementKind.LifetimeBudget, Id(900), "IRR");
        var maximum = BigInteger.Pow(10, 38) - 1;
        var bucket = new CampaignClaimBucketBalance(CampaignCapacityBucketKey.Create(identity)!, identity, 0,
            "unlimited", null, 0, maximum - 1, 9);
        Assert.True(CampaignClaimLifecycle.HasTerminalHeadroom(bucket, 1));
        Assert.False(CampaignClaimLifecycle.HasTerminalHeadroom(bucket, 2));
        Assert.False(CampaignClaimLifecycle.HasTerminalHeadroom(bucket with { Reserved = 1 }, 1));
        var final = bucket with { Consumed = 0, Version = long.MaxValue - 2 };
        Assert.True(CampaignClaimLifecycle.HasTerminalHeadroom(final, 1));
        Assert.False(CampaignClaimLifecycle.HasTerminalHeadroom(final with { Version = long.MaxValue - 1 }, 1));
        Assert.False(CampaignClaimLifecycle.HasTerminalHeadroom(final with { Reserved = 1 }, 1));
        Assert.True(CampaignClaimLifecycle.HasTerminalHeadroom(final with { Reserved = 1, Version = long.MaxValue - 3 }, 1));
    }

    [Fact]
    public void Claim_lifecycle_moves_frozen_winner_only_and_never_reprices_terminal_transition()
    {
        var f = SearchStage(secondBudget: 400000, secondRemaining: 249999, maximumStack: 1);
        var (set, e, owner) = Acceptance(f);
        var initial = CampaignAcceptedPlanPolicy.Evaluate(set, f.First.Authority, f.Capacity, f.First.Policy, e, owner,
            StageBudget(), default).Receipt!;
        var accepted = CampaignAcceptedPlanPolicy.Revalidate(owner.Header, initial.Hashes, set, f.First.Authority, f.Capacity,
            f.First.Policy, e, owner, StageBudget(), default).Receipt!;
        var rows = accepted.LocalFence.Buckets.Select(b => new CampaignClaimBucketBalance(b.BucketKey, b.Identity, b.Scale,
            b.LimitMode, b.EffectiveLimitUnits, BigInteger.Zero,
            b.EffectiveLimitUnits.HasValue ? b.EffectiveLimitUnits.Value - b.AvailableUnits!.Value : 0L, b.OwnerVersion)).ToArray();
        var claimId = Id(25000);
        Assert.Null(PromotionClaimAllocationProjection.Project(claimId, initial, StageBudget(), default));
        var allocations = PromotionClaimAllocationProjection.Project(claimId, accepted, StageBudget(), default)!;
        var award = Assert.Single(allocations.Where(x => x.RowKind == "award"));
        var share = Assert.Single(allocations.Where(x => x.RowKind == "share"));
        Assert.Equal(f.First.Source.Candidate.Id.CampaignId, award.CampaignId);
        Assert.Equal(150000L, award.AmountMinor);
        Assert.Equal(award.AmountMinor, share.AmountMinor);
        Assert.Equal(award.Ordinal, share.ParentOrdinal);
        Assert.Equal(0L, share.ResidualMinor);
        Assert.All(allocations, row => Assert.Equal(
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(row.Snapshot))).ToLowerInvariant(),
            row.SnapshotHash));
        Assert.Null(PromotionClaimAllocationProjection.Project(claimId, accepted with { ClaimEvidence = null }, StageBudget(), default));
        Assert.Equal(CampaignClaimDomainOutcome.RepriceRequired, CampaignClaimLifecycle.Reserve(claimId, initial,
            initial.LocalFence, rows, At, StageBudget(), default).Outcome);
        var result = CampaignClaimLifecycle.Reserve(claimId, accepted, accepted.LocalFence, rows, At, StageBudget(), default);
        Assert.Equal(CampaignClaimDomainOutcome.Prepared, result.Outcome);
        var claim = result.State!;
        Assert.Equal(PromotionClaimStatus.Reserved, claim.Status);
        Assert.Equal(1L, claim.Version);
        Assert.Equal(3, claim.Demands.Count);
        Assert.All(result.Changes!, change =>
        {
            Assert.Equal(f.First.Source.Candidate.Id.CampaignId, change.After.Identity.CampaignId);
            Assert.Equal(change.ReservedDelta, (long)change.After.Reserved);
            Assert.Equal(0L, change.ConsumedDelta);
        });
        var terminalBalances = result.Changes!.Select(c => c.After).ToArray();
        var terminal = new CampaignClaimTerminalAuthority(true, true, CampaignClaimDomainOperation.Commit, owner.Header.Scope,
            claimId, owner.Header.CheckoutId, owner.Header.OrderIntentId, 1, Id(25001), Id(25002),
            PromotionClaimReleaseReason.Unspecified, false, "TEST-ONLY-ORDER");
        // A subsequent cap reduction must not corrupt or retroactively invalidate the existing reservation.
        var reducedCap = terminalBalances.Select(b => b.Identity.Kind == CampaignSelectedMovementKind.LifetimeBudget
            ? b with { LimitMode = "limited", EffectiveLimitUnits = 0, Version = b.Version + 1 } : b).ToArray();
        var commit = CampaignClaimLifecycle.Transition(claim, terminal, reducedCap, At.AddMinutes(1), StageBudget(), default);
        Assert.Equal(CampaignClaimDomainOutcome.Prepared, commit.Outcome);
        Assert.Equal(PromotionClaimStatus.Consumed, commit.State!.Status);
        Assert.Equal(terminal.OrderId, commit.State.ConsumedOrderId);
        Assert.All(commit.Changes!, c => { Assert.Equal(BigInteger.Zero, c.After.Reserved); Assert.Equal(c.After.Consumed, new BigInteger(c.ConsumedDelta)); });
        Assert.Null(CampaignClaimLifecycle.Transition(commit.State, terminal, reducedCap, At.AddMinutes(1), StageBudget(), default).Changes);
        Assert.Null(CampaignClaimLifecycle.Transition(claim, terminal, reducedCap, claim.ExpiresAt, StageBudget(), default).Changes);
        var late = CampaignClaimLifecycle.Transition(claim, terminal with { ExpiryBarrierApproved = true }, reducedCap,
            claim.ExpiresAt, StageBudget(), default);
        Assert.Equal(CampaignClaimDomainOutcome.ExpiredInsteadOfCommit, late.Outcome);
        Assert.Equal(PromotionClaimStatus.Expired, late.State!.Status);
        Assert.Null(late.State.ConsumedOrderId);
        Assert.All(late.Changes!, c => { Assert.Equal(BigInteger.Zero, c.After.Reserved); Assert.Equal(0L, c.ConsumedDelta); });

        var release = CampaignClaimLifecycle.Transition(claim, terminal with { Operation = CampaignClaimDomainOperation.Release,
            ReleaseReason = PromotionClaimReleaseReason.CheckoutCancelled }, reducedCap, At.AddMinutes(1), StageBudget(), default);
        Assert.Equal(PromotionClaimStatus.Released, release.State!.Status);
        Assert.All(release.Changes!, c => Assert.Equal(BigInteger.Zero, c.After.Reserved));
        var invalid = reducedCap.Select((b, i) => i == reducedCap.Length - 1 ? b with { Reserved = 0 } : b).ToArray();
        var rejected = CampaignClaimLifecycle.Transition(claim, terminal, invalid, At.AddMinutes(1), StageBudget(), default);
        Assert.Null(rejected.State);
        Assert.Null(rejected.Changes);
        Assert.Null(CampaignClaimLifecycle.Transition(claim, terminal with { ExpectedVersion = 2 }, reducedCap, At, StageBudget(), default).Changes);
    }
}
