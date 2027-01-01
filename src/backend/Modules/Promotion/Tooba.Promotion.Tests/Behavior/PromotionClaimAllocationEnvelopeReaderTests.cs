using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionClaimAllocationEnvelopeReaderTests
{
    private static readonly string Hash = new('a', 64);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private sealed record Fixture(PromotionClaimRow Claim, PromotionClaimCampaignRow Campaign,
        PromotionClaimReceipt Receipt, PromotionClaimAllocationRow[] Rows);
    private static CampaignRewardWorkBudget Budget() => new(new(100000, 1000000));

    private static Fixture Create(bool incorrectSeller = false,
        CampaignRewardCostDimension dimension = CampaignRewardCostDimension.Merchandise)
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var claim = new PromotionClaimRow
        {
            ClaimId = Guid.NewGuid(), ScopeFingerprint = Hash, ActorUserId = Guid.NewGuid(), CustomerId = Guid.NewGuid(),
            CartId = Guid.NewGuid(), CartVersion = 1, CheckoutId = Guid.NewGuid(), OrderIntentId = Guid.NewGuid(),
            PlanId = Hash, AcceptedFingerprint = Hash, PolicyVersion = 1, PolicyFingerprint = Hash, Generation = 1,
            Currency = "IRR", CurrencyScale = 0, Status = "reserved", Version = 1,
            AcceptedFrom = now, CreatedAt = now.AddSeconds(1), ExpiresAt = now.AddMinutes(20)
        };
        var campaign = new PromotionClaimCampaignRow
        {
            ClaimId = claim.ClaimId, CampaignId = Guid.NewGuid(), RevisionId = Guid.NewGuid(),
            CommercialRevision = 1, PublicationVersion = 1, Epoch = 1, TermsFingerprint = Hash, PayloadHash = Hash,
            PolicyVersion = 1, PolicyFingerprint = Hash, EvidenceHash = Hash,
            WindowFrom = claim.AcceptedFrom, WindowUntil = claim.ExpiresAt
        };
        var receipt = new PromotionClaimReceipt(Guid.NewGuid(), claim.ClaimId,
            new(claim.ClaimId, claim.CheckoutId, PromotionClaimStatus.Reserved, 1, claim.ExpiresAt), Guid.NewGuid());
        var benefit = Guid.NewGuid(); var plan = Guid.NewGuid(); var allocation = Guid.NewGuid();
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        var policy = new { version = 1, fingerprint = Hash };
        PromotionClaimAllocationRow Row(int ordinal, int? parent, long amount) => new()
        {
            ClaimId = claim.ClaimId, CampaignId = campaign.CampaignId, Ordinal = ordinal,
            RowKind = parent is null ? "award" : "share", ParentOrdinal = parent, BenefitId = benefit,
            Dimension = (int)dimension, AmountMinor = amount, FunderRole = parent is null ? null : "platform",
            FundingAllocationId = parent is null ? null : allocation, SnapshotVersion = 1, Snapshot = "", SnapshotHash = ""
        };
        object Portion(Guid seller, long amount) => new
        {
            minor = amount, sellerId = seller, lineId = Guid.NewGuid(), priceId = Guid.NewGuid(),
            tierId = (Guid?)null, componentId = (Guid?)null, groupId = (Guid?)null, giftRowId = (Guid?)null
        };

        // Common shape serialized exactly as the existing writer. Detail is intentionally
        // not a typed H1 award: the later dimension mapper must independently validate it.
        var award = Row(0, null, 101);
        SetPayload(award, JsonSerializer.Serialize(new
        {
            schema = 1, campaign = new { campaign.CampaignId, campaign.RevisionId }, benefitId = benefit,
            dimension, giftRowId = (Guid?)null, currency = claim.Currency, currencyScale = claim.CurrencyScale,
            policy, acceptedFingerprint = Hash, commitmentFingerprint = Hash,
            portions = new[] { Portion(first, 60), Portion(second, 41) },
            authoredPlan = new
            {
                planId = plan, planScope = "campaign_default", benefitId = (Guid?)null, mode = "single",
                allocations = new[] { new { allocationId = allocation, partyType = "platform", partyId = (Guid?)null,
                    shareBps = 10000 } }
            },
            aggregateRounding = new[] { new { allocationId = allocation, shareBps = 10000, amountMinor = 101L,
                roundingResidualMinor = 0L } }, detail = new { fixture = true }
        }, Json));
        PromotionClaimAllocationRow Share(int ordinal, Guid seller, long amount)
        {
            var row = Row(ordinal, 0, amount);
            SetPayload(row, JsonSerializer.Serialize(new
            {
                schema = 1, policy, actualShare = new
                {
                    dimension, planId = plan, allocationId = allocation, allocationOrder = 0, partyType = "platform",
                    providerPartyId = (Guid?)null, attributedSellerPartyId = seller, minor = amount,
                    limit = new { limitId = (Guid?)null, capMinor = (long?)null }, giftRowId = (Guid?)null,
                    effectiveCommitmentId = (Guid?)null, frozenShareId = (Guid?)null
                },
                reversal = new
                {
                    campaign.RevisionId, planId = plan, allocationId = allocation, dimension, partyType = "platform",
                    providerId = (Guid?)null, attributedSellerId = seller, reference = "fixture-route", version = "1",
                    validFrom = claim.AcceptedFrom, validUntil = claim.ExpiresAt
                }
            }, Json));
            return row;
        }
        return new(claim, campaign, receipt, [award, Share(1, first, 60), Share(2, incorrectSeller ? first : second, 41)]);
    }

    private static void SetPayload(PromotionClaimAllocationRow row, string text)
    {
        row.Snapshot = text;
        row.SnapshotHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    private static PromotionClaimAllocationManifest Manifest(Fixture f) =>
        Assert.IsType<PromotionClaimAllocationManifest>(PromotionClaimAllocationIntegrity.CaptureAtReserve(
            f.Claim, f.Campaign, f.Receipt, f.Rows, Budget(), default));

    private static IReadOnlyList<PromotionClaimAllocationEnvelope>? Read(Fixture f, PromotionClaimAllocationManifest? manifest) =>
        PromotionClaimAllocationEnvelopeReader.ReadVerified(manifest, f.Claim, f.Campaign, f.Receipt, f.Rows, Budget(), default);

    [Fact]
    public void Multiple_sellers_preserve_exact_original_order_shares_and_one_aggregate_rounding()
    {
        var f = Create();
        var manifest = Manifest(f);
        var result = Assert.Single(Read(f with { Rows = f.Rows.Reverse().ToArray() }, manifest)!);
        Assert.Equal(101L, result.AmountMinor);
        Assert.Equal(new long[] { 60, 41 }, result.Portions.Select(x => x.AmountMinor).ToArray());
        Assert.Equal(new long[] { 60, 41 }, result.FundingShares.Select(x => x.AmountMinor).ToArray());
        Assert.Equal(new[] { 1, 2 }, result.FundingShares.Select(x => x.ShareOrdinal).ToArray());
        Assert.Equal(result.Portions.Select(x => x.SellerId).ToArray(), result.FundingShares.Select(x => x.AttributedSellerId).ToArray());
        Assert.Equal(101L, Assert.Single(result.FundingRounding).AmountMinor);
        Assert.True(result.Detail.GetProperty("fixture").GetBoolean()); // retained only inside owner
    }

    [Fact]
    public void Wrong_seller_attribution_is_denied_even_when_total_and_all_row_hashes_match()
    {
        var f = Create(incorrectSeller: true);
        Assert.Null(Read(f, Manifest(f)));
    }

    [Fact]
    public void Missing_manifest_duplicate_payload_field_and_repeated_residual_are_denied()
    {
        var f = Create();
        Assert.Null(Read(f, null));
        var original = Manifest(f);
        var snapshot = f.Rows[0].Snapshot;
        SetPayload(f.Rows[0], snapshot.Replace("\"schema\":1", "\"schema\":1,\"schema\":1", StringComparison.Ordinal));
        Assert.Null(Read(f, original));
        Assert.Null(Read(f, Manifest(f))); // even freshly hashed malformed bytes are ambiguous
        SetPayload(f.Rows[0], snapshot);
        f.Rows[1].ResidualMinor = 0;
        Assert.Null(Read(f, Manifest(f))); // aggregate rounding cannot be duplicated across positive seller rows
    }

    [Fact]
    public void Deferred_dimension_never_becomes_materializable_common_h1_evidence()
    {
        var f = Create(dimension: CampaignRewardCostDimension.DeferredCredit);
        Assert.Null(Read(f, Manifest(f)));
    }

    private static Fixture FullMerchandise(bool wrongLineMoney = false)
    {
        var f = Create();
        var award = System.Text.Json.Nodes.JsonNode.Parse(f.Rows[0].Snapshot)!.AsObject();
        var lines = award["portions"]!.AsArray().Select(p =>
        {
            var amount = p!["minor"]!.GetValue<long>();
            return new
            {
                lineId = p["lineId"]!.GetValue<Guid>(), sellerId = p["sellerId"]!.GetValue<Guid>(),
                priceId = p["priceId"]!.GetValue<Guid>(), offerId = Guid.NewGuid(), productId = Guid.NewGuid(),
                bundle = (object?)null, quantityPrecision = 0, matchedQuantityScaled = 1L, consumedQuantityScaled = 0L,
                originalBaseMinor = 200L, preBenefitMinor = 200L,
                discountMinor = wrongLineMoney ? 101L - amount : amount,
                remainingMinor = 200L - (wrongLineMoney ? 101L - amount : amount)
            };
        }).ToArray();
        award["detail"] = System.Text.Json.JsonSerializer.SerializeToNode(new
        {
            family = CampaignSelectedMerchandiseFamily.Percentage, lines,
            quantitySlices = Array.Empty<object>(), setPriceGroups = (object?)null,
            economicBundle = (object?)null, tierComponents = (object?)null
        }, Json);
        SetPayload(f.Rows[0], award.ToJsonString(Json));
        return f;
    }

    private static PromotionClaimAllocationsSnapshot? ReadTyped(Fixture f, PromotionClaimAllocationManifest? manifest,
        DateTimeOffset? observedAt = null) => PromotionClaimAllocationDetailReader.ProjectVerified(
            manifest, f.Claim, f.Campaign, f.Receipt, f.Rows, observedAt ?? f.Claim.CreatedAt, Budget(), default);

    [Fact]
    public void Typed_h1_merchandise_preserves_exact_line_and_funding_facts_without_repricing()
    {
        var f = FullMerchandise();
        var manifest = Manifest(f);
        var result = Assert.IsType<PromotionClaimAllocationsSnapshot>(ReadTyped(f, manifest));
        Assert.Equal(manifest.Fingerprint, result.SnapshotFingerprint);
        var award = Assert.Single(result.Awards);
        Assert.Equal(new long[] { 60, 41 }, award.PaidLines.Select(x => x.DiscountMinor).ToArray());
        Assert.Equal(new long[] { 140, 159 }, award.PaidLines.Select(x => x.RemainingMinor).ToArray());
        Assert.Equal(award.Portions.Select(x => x.LineId), award.PaidLines.Select(x => (Guid?)x.LineId));
        Assert.Equal(f.Receipt, result.OriginalReserveReceipt);
        Assert.Empty(award.ShipmentGroups);
        Assert.Null(award.Gift);
    }

    [Fact]
    public void Typed_h1_denies_wrong_per_line_amount_missing_detail_and_expired_reserved_claim()
    {
        var bad = FullMerchandise(wrongLineMoney: true);
        Assert.Null(ReadTyped(bad, Manifest(bad))); // total unchanged, exact line attribution wrong
        var absent = Create();
        Assert.Null(ReadTyped(absent, Manifest(absent)));
        var good = FullMerchandise();
        var manifest = Manifest(good);
        Assert.Null(ReadTyped(good, null));
        Assert.Null(ReadTyped(good, manifest, good.Claim.ExpiresAt));
    }

    // Pure binding fixture only. No live scope, authority, DB transaction or
    // writer capability is claimed by constructing this test key.
    private static PromotionReserveReceiptStore.Key ManifestKey(Fixture f) =>
        new(null!, null!, null!, f.Claim.ScopeFingerprint, Hash, Hash, f.Receipt.OperationId,
            f.Claim.ClaimId, f.Claim.CheckoutId, f.Receipt.EventId!.Value, f.Claim.CartId, f.Claim.CartVersion,
            f.Claim.OrderIntentId, f.Claim.AcceptedFingerprint, f.Claim.PolicyVersion,
            new(f.Claim.ActorUserId, f.Claim.CustomerId, null), f.Claim.AcceptedFrom, f.Claim.ExpiresAt,
            f.Claim.PolicyFingerprint, f.Claim.PlanId, f.Claim.Generation, f.Claim.Currency, f.Claim.CurrencyScale,
            f.Claim.AcceptedFrom, f.Claim.ExpiresAt, false);

    [Fact]
    public void Manifest_storage_binding_requires_original_reserve_and_exact_owner_receipt()
    {
        var f = FullMerchandise();
        var key = ManifestKey(f);
        var row = Assert.IsType<PromotionClaimAllocationManifestRow>(
            PromotionClaimAllocationManifestStore.Capture(key, f.Claim, f.Campaign, f.Receipt, f.Rows, Budget(), default));
        Assert.Equal(Manifest(f), PromotionClaimAllocationManifestStore.ValidateStored(row, key with { ReplayOnly = true },
            f.Claim, f.Campaign, f.Receipt));
        Assert.Null(PromotionClaimAllocationManifestStore.Capture(key with { ReplayOnly = true },
            f.Claim, f.Campaign, f.Receipt, f.Rows, Budget(), default));
        Assert.Null(PromotionClaimAllocationManifestStore.ValidateStored(row, key with { ReplayOnly = true, OperationId = Guid.NewGuid() },
            f.Claim, f.Campaign, f.Receipt));
        Assert.Null(PromotionClaimAllocationManifestStore.ValidateStored(row, key with { ReplayOnly = true, CartVersion = key.CartVersion + 1 },
            f.Claim, f.Campaign, f.Receipt));
        row.PrincipalScope = new string('b', 64);
        Assert.Null(PromotionClaimAllocationManifestStore.ValidateStored(row, key with { ReplayOnly = true }, f.Claim, f.Campaign, f.Receipt));
    }

    [Fact]
    public void Primary_read_budget_and_original_identity_deny_oversized_manifest_or_changed_request()
    {
        var f = FullMerchandise();
        var manifest = Manifest(f);
        Assert.True(PromotionClaimAllocationPrimaryReader.WithinReadBudget(manifest, Budget()));
        Assert.False(PromotionClaimAllocationPrimaryReader.WithinReadBudget(manifest with { RowCount = int.MaxValue }, Budget()));
        Assert.False(PromotionClaimAllocationPrimaryReader.WithinReadBudget(manifest with { RowCount = 100000 }, Budget()));
        var request = new ReadPromotionClaimAllocationsRequest(f.Claim.ClaimId, f.Claim.CheckoutId, f.Claim.CartId,
            f.Claim.CartVersion, f.Claim.OrderIntentId, f.Receipt.OperationId, f.Claim.AcceptedFingerprint, f.Claim.PolicyVersion);
        Assert.True(PromotionClaimAllocationsV2Reader.Valid(request));
        Assert.False(PromotionClaimAllocationsV2Reader.Valid(request with { ReserveOperationId = Guid.Empty }));
        Assert.False(PromotionClaimAllocationsV2Reader.Valid(request with { AcceptedPlanFingerprint = "unproved" }));
    }

    private static Fixture FullShipping(bool wrongMembership = false)
    {
        var f = Create(dimension: CampaignRewardCostDimension.Shipping);
        var award = JsonNode.Parse(f.Rows[0].Snapshot)!.AsObject();
        var groups = new List<CampaignRewardShippingAllocation>();
        var slices = new List<object>();
        foreach (var item in award["portions"]!.AsArray())
        {
            var p = item!.AsObject();
            var seller = p["sellerId"]!.GetValue<Guid>();
            var line = p["lineId"]!.GetValue<Guid>();
            var minor = p["minor"]!.GetValue<long>();
            var group = Guid.NewGuid();
            p["lineId"] = null; p["priceId"] = null; p["groupId"] = JsonValue.Create(group);
            var charge = new CampaignRewardShippingCharge(f.Claim.CartId, f.Claim.CartVersion, 12,
                group, seller, "STD", "IRR", 0, seller, "seller", "fixture-capture", 1,
                "fixture-quote", f.Claim.AcceptedFrom, f.Claim.ExpiresAt, 200);
            groups.Add(new(charge, [line], minor));
            var key = new CampaignCompositionResourceKey(CampaignCompositionResourceKind.ShipmentGroup, seller, group);
            slices.Add(new { slice = new CampaignSelectedQuantitySlice(key, 0, 0, 1),
                authority = new CampaignCompositionResourceAuthority(key, 0, 1, "fixture-group",
                    [wrongMembership ? Guid.NewGuid() : line]) });
        }
        award["detail"] = JsonSerializer.SerializeToNode(new { groups, shipmentSlices = slices }, Json);
        SetPayload(f.Rows[0], award.ToJsonString(Json));
        return f;
    }

    [Fact]
    public void Shipping_preserves_owner_capture_group_membership_and_exact_net_charge()
    {
        var f = FullShipping();
        var result = Assert.IsType<PromotionClaimAllocationsSnapshot>(ReadTyped(f, Manifest(f)));
        var award = Assert.Single(result.Awards);
        Assert.Equal(new long[] { 60, 41 }, award.ShipmentGroups.Select(g => g.DiscountMinor).ToArray());
        Assert.Equal(new long[] { 200, 200 }, award.ShipmentGroups.Select(g => g.ChargeMinor).ToArray());
        Assert.Equal(2, award.QuantitySlices.Count);
        var bad = FullShipping(true);
        Assert.Null(ReadTyped(bad, Manifest(bad)));
    }

    private static Fixture FullGift(bool wrongComponent = false)
    {
        var f = Create(dimension: CampaignRewardCostDimension.GiftCost);
        var awardRow = f.Rows[0]; var shareRow = f.Rows[1];
        var award = JsonNode.Parse(awardRow.Snapshot)!.AsObject();
        var share = JsonNode.Parse(shareRow.Snapshot)!.AsObject();
        var actual = share["actualShare"]!.AsObject();
        var supplier = actual["attributedSellerPartyId"]!.GetValue<Guid>();
        var plan = actual["planId"]!.GetValue<Guid>();
        var allocation = actual["allocationId"]!.GetValue<Guid>();
        var gift = Guid.NewGuid(); var commitment = Guid.NewGuid(); var frozenShare = Guid.NewGuid();
        var bundle = Guid.NewGuid(); var offer = Guid.NewGuid(); var otherOffer = Guid.NewGuid();
        var variant = Guid.NewGuid(); var otherVariant = Guid.NewGuid();
        var shippingType = Guid.NewGuid();
        var qp = new CampaignRewardQuantityFact(Guid.NewGuid(), 0, 1m, QuantityRoundingMode.Nearest);
        var giftRow = new CampaignRewardGiftAwardRow(gift, null, commitment, commitment, null, null, null, null,
            supplier, plan, "fixture-supplier", "bundle", offer, bundle, 1, Hash, Guid.NewGuid(), 1m, 1m,
            101, 101, 101, [new(frozenShare, allocation, 0, "platform", null, 10000, 101, 101)],
            [new(offer, variant, supplier, 2m, 2m, qp), new(otherOffer, otherVariant, supplier, 3m, 3m, qp)]);
        var key = new CampaignCompositionResourceKey(CampaignCompositionResourceKind.GrantDimension, supplier,
            Guid.NewGuid(), Dimension: CampaignPlanDimension.GiftCost);
        award["giftRowId"] = JsonValue.Create(gift);
        award["portions"] = JsonSerializer.SerializeToNode(new[] { new
        {
            minor = 101L, sellerId = supplier, lineId = (Guid?)null, priceId = (Guid?)null, tierId = (Guid?)null,
            componentId = (Guid?)null, groupId = (Guid?)null, giftRowId = gift
        } }, Json);
        award["detail"] = JsonSerializer.SerializeToNode(new
        {
            row = giftRow,
            fulfillment = new[]
            {
                new { effectiveCommitmentId = commitment, offerId = offer, variantId = variant, supplierId = supplier,
                    responsibility = "Seller", shippingTypeId = shippingType, weightGrams = (long?)10 },
                new { effectiveCommitmentId = commitment, offerId = otherOffer, variantId = wrongComponent ? Guid.NewGuid() : otherVariant,
                    supplierId = supplier, responsibility = "Seller", shippingTypeId = shippingType, weightGrams = (long?)20 }
            },
            includesBenefitSlices = true, paidSlices = Array.Empty<object>(),
            grantSlices = new[] { new { slice = new CampaignSelectedQuantitySlice(key, 0, 0, 1),
                authority = new CampaignCompositionResourceAuthority(key, 0, 1, "fixture-gift", []) } }
        }, Json);
        awardRow.CommitmentId = commitment; awardRow.QuantityScale = 0; awardRow.QuantityScaled = 1;
        actual["minor"] = JsonValue.Create(101L); actual["giftRowId"] = JsonValue.Create(gift);
        actual["effectiveCommitmentId"] = JsonValue.Create(commitment); actual["frozenShareId"] = JsonValue.Create(frozenShare);
        shareRow.AmountMinor = 101; shareRow.CommitmentId = commitment; shareRow.ResidualMinor = 0;
        SetPayload(awardRow, award.ToJsonString(Json)); SetPayload(shareRow, share.ToJsonString(Json));
        return f with { Rows = [awardRow, shareRow] };
    }

    [Fact]
    public void Gift_bundle_preserves_zero_consideration_original_share_and_normalized_component_quantities()
    {
        var f = FullGift();
        var original = Manifest(f);
        var result = Assert.IsType<PromotionClaimAllocationsSnapshot>(ReadTyped(f, original));
        var award = Assert.Single(result.Awards);
        var gift = Assert.IsType<PromotionClaimGiftAllocation>(award.Gift);
        Assert.Equal(101L, award.AmountMinor);
        Assert.Equal(new long[] { 2, 3 }, gift.Components.Select(c => c.GrantedQuantityScaled).ToArray());
        Assert.NotNull(Assert.Single(award.FundingShares).FrozenShareId);
        var bad = FullGift(true);
        Assert.Null(ReadTyped(bad, Manifest(bad)));
        // After consume, the original immutable proof remains readable, not
        // a new gift award and not permission to repeat stock or funding effects.
        f.Claim.Status = "consumed"; f.Claim.Version = 2;
        f.Claim.ConsumedOrderId = Guid.NewGuid(); f.Claim.TerminalAt = f.Claim.CreatedAt.AddSeconds(1);
        f.Campaign.OrderId = f.Claim.ConsumedOrderId;
        var historical = Assert.IsType<PromotionClaimAllocationsSnapshot>(ReadTyped(f, original, f.Claim.ExpiresAt.AddDays(1)));
        Assert.Equal(original.Fingerprint, historical.SnapshotFingerprint);
        Assert.Equal(PromotionClaimStatus.Consumed, historical.CurrentClaim.Status);
        Assert.Equal(f.Receipt, historical.OriginalReserveReceipt);
    }
}
