using System.Text.Json;
using Tooba.Promotion.Contracts.Checkout.V2;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionClaimAllocationsContractTests
{
    [Fact]
    public void H1_contract_roundtrip_preserves_original_reserve_and_historical_funding_rows()
    {
        // Wire-shape fixture only; not a producer, permission, payment or persistence proof.
        var claim = Guid.NewGuid();
        var checkout = Guid.NewGuid();
        var reserve = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var line = Guid.NewGuid();
        var price = Guid.NewGuid();
        var plan = Guid.NewGuid();
        var allocation = Guid.NewGuid();
        var revision = Guid.NewGuid();
        var hash = new string('a', 64);
        var until = DateTimeOffset.Parse("2026-12-31T08:00:00Z");
        var reserved = new PromotionClaimSnapshot(claim, checkout, PromotionClaimStatus.Reserved, 1, until);
        var receipt = new PromotionClaimReceipt(reserve, claim, reserved, null);
        var route = new PromotionClaimReversalRoute(revision, plan, allocation,
            PromotionClaimAllocationDimension.Merchandise, "platform", null, seller, "owner-route", "7",
            until.AddHours(-1), until);
        var share = new PromotionClaimFundingShare(1, plan, allocation, 0, "platform", null, seller,
            101, null, null, null, hash, route);
        var paid = new PromotionClaimPaidLineAllocation(line, seller, price, Guid.NewGuid(), null, null,
            2, 150, 50, 1000, 1000, 101, 899);
        var award = new PromotionClaimAwardAllocation(0, Guid.NewGuid(),
            PromotionClaimAllocationDimension.Merchandise, 101, hash,
            [new(101, seller, line, price, null, null, null, null)], [paid], [], null, null, [], [],
            [new(allocation, 10000, 101, 0)], [share]);
        var snapshot = new PromotionClaimAllocationsSnapshot(1,
            reserved with { Status = PromotionClaimStatus.Consumed, Version = 2 }, receipt,
            Guid.NewGuid(), 3, Guid.NewGuid(), hash, hash, hash, 7, 1, "IRR", 0,
            new(Guid.NewGuid(), revision, 1, 3, 2, hash, hash, hash), hash, [award]);

        var roundtrip = JsonSerializer.Deserialize<PromotionClaimAllocationsSnapshot>(
            JsonSerializer.Serialize(snapshot))!;

        Assert.Equal(PromotionClaimStatus.Consumed, roundtrip.CurrentClaim.Status);
        Assert.Equal(PromotionClaimStatus.Reserved, roundtrip.OriginalReserveReceipt.Claim!.Status);
        Assert.Equal(reserve, roundtrip.OriginalReserveReceipt.OperationId);
        Assert.Equal(0, roundtrip.CurrencyScale);
        Assert.Equal(snapshot.SnapshotFingerprint, roundtrip.SnapshotFingerprint);
        var actual = Assert.Single(roundtrip.Awards);
        Assert.Equal(101L, actual.AmountMinor);
        Assert.Equal(paid, Assert.Single(actual.PaidLines));
        Assert.Equal(share, Assert.Single(actual.FundingShares));
        Assert.Null(Assert.Single(actual.FundingShares).ProviderPartyId);
        Assert.Equal(101L, Assert.Single(actual.FundingRounding).AmountMinor);
        Assert.Empty(actual.ShipmentGroups);
        Assert.Null(actual.Gift);
    }
}
