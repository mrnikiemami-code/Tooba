using System.Security.Cryptography;
using System.Text;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionClaimAllocationIntegrityTests
{
    private static readonly string Hash = new('a', 64);
    private sealed record Fixture(PromotionClaimRow Claim, PromotionClaimCampaignRow Campaign,
        PromotionClaimReceipt Receipt, PromotionClaimAllocationRow[] Rows);
    private static CampaignRewardWorkBudget Budget() => new(new(100000, 1000000));

    private static Fixture Create()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var claim = new PromotionClaimRow
        {
            ClaimId = Guid.NewGuid(), ScopeFingerprint = Hash, ActorUserId = Guid.NewGuid(), CustomerId = Guid.NewGuid(),
            CartId = Guid.NewGuid(), CartVersion = 2, CheckoutId = Guid.NewGuid(), OrderIntentId = Guid.NewGuid(),
            PlanId = Hash, AcceptedFingerprint = Hash, PolicyVersion = 1, PolicyFingerprint = Hash, Generation = 1,
            Currency = "IRR", CurrencyScale = 0, Status = "reserved", Version = 1,
            AcceptedFrom = now, CreatedAt = now.AddSeconds(1), ExpiresAt = now.AddMinutes(20)
        };
        var campaign = new PromotionClaimCampaignRow
        {
            ClaimId = claim.ClaimId, CampaignId = Guid.NewGuid(), RevisionId = Guid.NewGuid(),
            CommercialRevision = 1, PublicationVersion = 1, Epoch = 1, TermsFingerprint = Hash,
            PayloadHash = Hash, PolicyVersion = claim.PolicyVersion, PolicyFingerprint = claim.PolicyFingerprint,
            EvidenceHash = Hash, WindowFrom = claim.AcceptedFrom, WindowUntil = claim.ExpiresAt
        };
        var receipt = new PromotionClaimReceipt(Guid.NewGuid(), claim.ClaimId,
            new(claim.ClaimId, claim.CheckoutId, PromotionClaimStatus.Reserved, 1, claim.ExpiresAt), Guid.NewGuid());
        PromotionClaimAllocationRow Row(int ordinal, Guid benefit, int? parent, long amount)
        {
            var row = new PromotionClaimAllocationRow
            {
                ClaimId = claim.ClaimId, CampaignId = campaign.CampaignId, Ordinal = ordinal,
                RowKind = parent is null ? "award" : "share", ParentOrdinal = parent,
                BenefitId = benefit, Dimension = (int)CampaignRewardCostDimension.Merchandise, AmountMinor = amount,
                FunderRole = parent is null ? null : "platform",
                FundingAllocationId = parent is null ? null : Guid.NewGuid(),
                SnapshotVersion = 1, Snapshot = "", SnapshotHash = ""
            };
            // Synthetic persistence-byte fixture only; it is never a signed owner
            // fact, typed H1 projection, actual reserve or economic approval.
            SetPayload(row, "{}");
            return row;
        }
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        return new(claim, campaign, receipt,
            [Row(0, first, null, 101), Row(1, first, 0, 101),
                Row(2, second, null, 51), Row(3, second, 2, 51)]);
    }

    private static void SetPayload(PromotionClaimAllocationRow row, string text)
    {
        row.Snapshot = text;
        row.SnapshotHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    private static PromotionClaimAllocationManifest? Capture(Fixture f) =>
        PromotionClaimAllocationIntegrity.CaptureAtReserve(f.Claim, f.Campaign, f.Receipt, f.Rows, Budget(), default);

    private static bool Verify(Fixture f, PromotionClaimAllocationManifest? expected) =>
        PromotionClaimAllocationIntegrity.Matches(expected, f.Claim, f.Campaign, f.Receipt, f.Rows, Budget(), default);

    [Fact]
    public void Complete_manifest_is_stable_across_row_order_and_terminal_readback()
    {
        var f = Create();
        var original = Assert.IsType<PromotionClaimAllocationManifest>(Capture(f));
        Assert.Equal(4, original.RowCount);
        Assert.True(CampaignCanonicalWriter.IsFingerprint(original.Fingerprint));
        Assert.Equal(original, Capture(f with { Rows = f.Rows.Reverse().ToArray() }));
        Assert.True(Verify(f, original));

        f.Claim.Status = "consumed";
        f.Claim.Version = 2;
        f.Claim.ConsumedOrderId = Guid.NewGuid();
        f.Claim.TerminalAt = f.Claim.CreatedAt.AddSeconds(1);
        f.Campaign.OrderId = f.Claim.ConsumedOrderId;
        Assert.True(Verify(f, original));
        Assert.Null(Capture(f)); // never create historical proof after reserve
    }

    [Fact]
    public void Missing_complete_award_even_with_valid_remaining_hashes_and_sums_is_rejected()
    {
        var f = Create();
        var original = Assert.IsType<PromotionClaimAllocationManifest>(Capture(f));
        var subset = f with { Rows = f.Rows.Take(2).ToArray() };
        Assert.NotNull(Capture(subset)); // proves local shape alone cannot establish completeness
        Assert.False(Verify(subset, original));
        Assert.False(Verify(f, null)); // legacy without original manifest
        Assert.False(Verify(f, original with { SchemaVersion = 2 }));
    }

    [Fact]
    public void Row_bytes_and_relational_metadata_are_frozen_even_if_attacker_rehashes_row()
    {
        var f = Create();
        var original = Assert.IsType<PromotionClaimAllocationManifest>(Capture(f));
        f.Rows[0].Snapshot = "{\"changed\":true}";
        Assert.Null(Capture(f));
        Assert.False(Verify(f, original));

        SetPayload(f.Rows[0], "{\"changed\":true}");
        Assert.NotNull(Capture(f)); // new digest cannot replace the original persisted one
        Assert.False(Verify(f, original));
        SetPayload(f.Rows[0], "{}");
        Assert.True(Verify(f, original));

        f.Rows[0].LineId = Guid.NewGuid(); // relational metadata is part of the digest too
        Assert.False(Verify(f, original));
    }

    [Fact]
    public void Rejects_wrong_parent_duplicate_ordinal_foreign_claim_and_changed_money()
    {
        var f = Create();
        var original = Assert.IsType<PromotionClaimAllocationManifest>(Capture(f));
        Assert.Null(Capture(f with { Rows = [f.Rows[0], f.Rows[1], f.Rows[2], f.Rows[2]] }));

        f.Rows[3].ParentOrdinal = 0;
        Assert.Null(Capture(f));
        f.Rows[3].ParentOrdinal = 2;

        f.Rows[3].ClaimId = Guid.NewGuid();
        Assert.Null(Capture(f));
        f.Rows[3].ClaimId = f.Claim.ClaimId;

        f.Rows[3].AmountMinor = 52;
        Assert.Null(Capture(f));
        f.Rows[2].AmountMinor = 52;
        Assert.NotNull(Capture(f));
        Assert.False(Verify(f, original));
    }

    [Fact]
    public void Manifest_is_bound_to_the_original_operation_scope_and_revision()
    {
        var f = Create();
        var original = Assert.IsType<PromotionClaimAllocationManifest>(Capture(f));
        Assert.False(Verify(f with { Receipt = f.Receipt with { OperationId = Guid.NewGuid() } }, original));
        Assert.False(Verify(f with { Receipt = f.Receipt with { EventId = Guid.NewGuid() } }, original));
        Assert.False(Verify(f with { Receipt = f.Receipt with { ClaimId = Guid.NewGuid() } }, original));
        f.Campaign.RevisionId = Guid.NewGuid();
        Assert.False(Verify(f, original));
        f.Claim.ScopeFingerprint = new string('b', 64);
        Assert.False(Verify(f, original));
    }

    [Fact]
    public void Work_exhaustion_and_cancellation_do_not_return_a_partial_manifest()
    {
        var f = Create();
        Assert.Throws<CampaignCompositionBudgetExceededException>(() =>
            PromotionClaimAllocationIntegrity.CaptureAtReserve(f.Claim, f.Campaign, f.Receipt, f.Rows,
                new CampaignRewardWorkBudget(new(1, 1)), default));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            PromotionClaimAllocationIntegrity.CaptureAtReserve(f.Claim, f.Campaign, f.Receipt, f.Rows, Budget(), cts.Token));
    }
    [Fact]
    public void Prevalidated_payloads_cannot_be_replaced_between_preflight_and_locked_capture()
    {
        var f = Create();
        var prepared = Assert.IsType<PromotionClaimAllocationIntegrity.PreparedRows>(
            PromotionClaimAllocationIntegrity.PrepareRows(f.Rows, Budget(), default));
        Assert.Equal(Capture(f), PromotionClaimAllocationIntegrity.CaptureAtReserve(
            f.Claim, f.Campaign, f.Receipt, f.Rows, Budget(), default, prepared));
        SetPayload(f.Rows[0], "{\"changed\":true}");
        Assert.Null(PromotionClaimAllocationIntegrity.CaptureAtReserve(
            f.Claim, f.Campaign, f.Receipt, f.Rows, Budget(), default, prepared));
        Assert.Null(PromotionClaimAllocationIntegrity.PrepareRows([f.Rows[0], f.Rows[0]], Budget(), default));
    }
}
