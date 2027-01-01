using System.Text;
using System.Text.Json;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

// Internal intermediate only. Detail stays in Promotion until a dimension-specific
// mapper validates and converts it to the typed H1 contract. This is not an H1 success,
// a new discount/funding allocator, owner permission or a reserve/read registration.
internal sealed record PromotionClaimAllocationEnvelope(int AwardOrdinal, Guid BenefitId,
    PromotionClaimAllocationDimension Dimension, long AmountMinor, string AwardSnapshotHash,
    Guid? GiftRowId, Guid? CommitmentId, string CommitmentFingerprint, Guid FundingPlanId,
    IReadOnlyList<PromotionClaimCostPortion> Portions,
    IReadOnlyList<PromotionClaimFundingRounding> FundingRounding,
    IReadOnlyList<PromotionClaimFundingShare> FundingShares, JsonElement Detail);

internal static class PromotionClaimAllocationEnvelopeReader
{
    private sealed record AuthoredAllocation(Guid Id, int Order, string Role, Guid? Party, int Bps);
    private sealed record Award(PromotionClaimAllocationRow Row, PromotionClaimAllocationDimension Dimension,
        Guid? Gift, string CommitmentFingerprint, Guid PlanId, IReadOnlyList<PromotionClaimCostPortion> Portions,
        IReadOnlyDictionary<Guid, AuthoredAllocation> Authored, IReadOnlyList<PromotionClaimFundingRounding> Rounding,
        JsonElement Detail);

    internal static IReadOnlyList<PromotionClaimAllocationEnvelope>? ReadVerified(
        PromotionClaimAllocationManifest? storedManifest, PromotionClaimRow claim, PromotionClaimCampaignRow campaign,
        PromotionClaimReceipt originalReserveReceipt, IReadOnlyList<PromotionClaimAllocationRow> rows,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (claim is not ({ Status: "reserved", Version: 1 } or { Status: "consumed", Version: 2 })
            || !PromotionClaimAllocationIntegrity.Matches(storedManifest, claim, campaign, originalReserveReceipt,
                rows, budget, token)) return null;
        try
        {
            // The manifest verifier proved unique contiguous ordinals; use direct bounded
            // indexing instead of a second sort or repeated parent/share scans.
            budget.ChargeWork(rows.Count);
            var ordered = new PromotionClaimAllocationRow[rows.Count];
            foreach (var row in rows) { token.ThrowIfCancellationRequested(); ordered[row.Ordinal] = row; }
            var result = new List<PromotionClaimAllocationEnvelope>();
            Award? parent = null;
            var shares = new List<(PromotionClaimAllocationRow Row, PromotionClaimFundingShare Share)>();
            var seen = new HashSet<(Guid Benefit, PromotionClaimAllocationDimension Dimension, Guid? Gift)>();
            string? commitmentFingerprint = null;
            foreach (var row in ordered)
            {
                token.ThrowIfCancellationRequested();
                using var doc = Parse(row.Snapshot, budget, token);
                if (row.RowKind == "award")
                {
                    if (parent is not null) result.Add(Finish(parent, shares, budget, token));
                    shares.Clear();
                    parent = ReadAward(row, doc.RootElement, claim, campaign, budget, token);
                    Need(seen.Add((row.BenefitId, parent.Dimension, parent.Gift)));
                    commitmentFingerprint ??= parent.CommitmentFingerprint;
                    Need(commitmentFingerprint == parent.CommitmentFingerprint);
                }
                else
                {
                    Need(parent is not null);
                    shares.Add((row, ReadShare(parent, row, doc.RootElement, claim, campaign)));
                }
            }
            Need(parent is not null);
            result.Add(Finish(parent, shares, budget, token));
            return Array.AsReadOnly(result.ToArray());
        }
        catch (CampaignCompositionBudgetExceededException) { throw; }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException
            or FormatException or OverflowException or ArgumentException)
        {
            return null; // no partial common allocation material
        }
    }

    private static Award ReadAward(PromotionClaimAllocationRow row, JsonElement root, PromotionClaimRow claim,
        PromotionClaimCampaignRow campaign, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        Header(root, claim);
        var candidate = root.GetProperty("campaign");
        Need(Id(candidate, "campaignId") == campaign.CampaignId && Id(candidate, "revisionId") == campaign.RevisionId
            && Id(root, "benefitId") == row.BenefitId && Int(root, "dimension") == row.Dimension
            && Text(root, "currency") == claim.Currency && Int(root, "currencyScale") == claim.CurrencyScale
            && Text(root, "acceptedFingerprint") == claim.AcceptedFingerprint);
        var dimension = Map(row.Dimension);
        var gift = MaybeId(root, "giftRowId");
        Need(dimension == PromotionClaimAllocationDimension.GiftCost
            ? gift.HasValue && row.CommitmentId.HasValue : !gift.HasValue && !row.CommitmentId.HasValue);
        var commitment = Text(root, "commitmentFingerprint");
        Need(CampaignCanonicalWriter.IsFingerprint(commitment));
        var portions = new List<PromotionClaimCostPortion>();
        foreach (var p in root.GetProperty("portions").EnumerateArray())
        {
            token.ThrowIfCancellationRequested(); budget.ChargeWork(1);
            var portion = new PromotionClaimCostPortion(Minor(p, "minor"), Id(p, "sellerId"),
                MaybeId(p, "lineId"), MaybeId(p, "priceId"), MaybeId(p, "tierId"),
                MaybeId(p, "componentId"), MaybeId(p, "groupId"), MaybeId(p, "giftRowId"));
            Need(portion.GiftRowId == gift);
            portions.Add(portion); // original order is the H1 source portion ordinal
        }
        Need(portions.Sum(p => p.AmountMinor) == row.AmountMinor);
        var plan = root.GetProperty("authoredPlan");
        var planId = Id(plan, "planId");
        var authored = new Dictionary<Guid, AuthoredAllocation>();
        int order = 0;
        foreach (var a in plan.GetProperty("allocations").EnumerateArray())
        {
            token.ThrowIfCancellationRequested(); budget.ChargeWork(1);
            var id = Id(a, "allocationId");
            var role = Text(a, "partyType");
            var party = MaybeId(a, "partyId");
            var bpsValue = a.GetProperty("shareBps");
            int bps = bpsValue.ValueKind == JsonValueKind.Null ? 10000 : bpsValue.GetInt32();
            Need(bps is >= 0 and <= 10000 && (role switch
            {
                "platform" => party is null,
                "seller" => true,
                "partner" => party.HasValue,
                _ => false
            }));
            Need(authored.TryAdd(id, new(id, order++, role, party, bps)));
        }
        Need(authored.Count > 0 && authored.Values.Sum(a => a.Bps) == 10000);
        var rounding = new List<PromotionClaimFundingRounding>();
        var roundIds = new HashSet<Guid>();
        foreach (var a in root.GetProperty("aggregateRounding").EnumerateArray())
        {
            token.ThrowIfCancellationRequested(); budget.ChargeWork(1);
            var r = new PromotionClaimFundingRounding(Id(a, "allocationId"), Int(a, "shareBps"),
                Minor(a, "amountMinor"), Minor(a, "roundingResidualMinor"));
            Need(authored.TryGetValue(r.AllocationId, out var original) && roundIds.Add(r.AllocationId)
                && r.ShareBps == original.Bps && r.RoundingResidualMinor is 0 or 1
                && r.AmountMinor - (long)((Int128)row.AmountMinor!.Value * original.Bps / 10000) == r.RoundingResidualMinor);
            rounding.Add(r);
        }
        Need(roundIds.Count == authored.Count && rounding.Sum(x => x.AmountMinor) == row.AmountMinor);
        var detail = root.GetProperty("detail");
        Need(detail.ValueKind == JsonValueKind.Object);
        return new(row, dimension, gift, commitment, planId, portions.AsReadOnly(), authored,
            rounding.AsReadOnly(), detail.Clone());
    }

    private static PromotionClaimFundingShare ReadShare(Award parent, PromotionClaimAllocationRow row, JsonElement root,
        PromotionClaimRow claim, PromotionClaimCampaignRow campaign)
    {
        Header(root, claim);
        var a = root.GetProperty("actualShare");
        var planId = Id(a, "planId"); var allocation = Id(a, "allocationId");
        var role = Text(a, "partyType"); var provider = MaybeId(a, "providerPartyId");
        var seller = Id(a, "attributedSellerPartyId"); var amount = Minor(a, "minor");
        var gift = MaybeId(a, "giftRowId"); var commitment = MaybeId(a, "effectiveCommitmentId");
        var frozenShare = MaybeId(a, "frozenShareId"); var order = Int(a, "allocationOrder");
        Need(planId == parent.PlanId && row.ParentOrdinal == parent.Row.Ordinal
            && row.BenefitId == parent.Row.BenefitId && row.Dimension == parent.Row.Dimension
            && Int(a, "dimension") == row.Dimension && amount > 0 && amount == row.AmountMinor
            && row.FunderRole == role && row.ProviderId == provider && row.FundingAllocationId == allocation
            && row.LineId is null && row.ComponentId is null && row.ShipmentGroupId is null
            && gift == parent.Gift && commitment == row.CommitmentId && commitment == parent.Row.CommitmentId
            && (gift.HasValue ? frozenShare.HasValue : !frozenShare.HasValue)
            && parent.Authored.TryGetValue(allocation, out var authored) && authored.Order == order
            && authored.Role == role && (role switch
            {
                "platform" => provider is null && authored.Party is null,
                "seller" => provider == seller && (authored.Party is null || authored.Party == seller),
                "partner" => provider.HasValue && provider == authored.Party,
                _ => false
            }));
        var r = root.GetProperty("reversal");
        var route = new PromotionClaimReversalRoute(Id(r, "revisionId"), Id(r, "planId"), Id(r, "allocationId"),
            Map(Int(r, "dimension")), Text(r, "partyType"), MaybeId(r, "providerId"),
            Id(r, "attributedSellerId"), Text(r, "reference"), Text(r, "version"),
            r.GetProperty("validFrom").GetDateTimeOffset(), r.GetProperty("validUntil").GetDateTimeOffset());
        Need(route.RevisionId == campaign.RevisionId && route.PlanId == planId && route.AllocationId == allocation
            && route.Dimension == parent.Dimension && route.PartyType == role && route.ProviderId == provider
            && route.AttributedSellerId == seller && route.ValidFrom <= claim.AcceptedFrom
            && route.ValidUntil >= claim.ExpiresAt && route.ValidUntil > route.ValidFrom);
        return new(row.Ordinal, planId, allocation, order, role, provider, seller, amount, gift, commitment,
            frozenShare, row.SnapshotHash, route);
    }

    private static PromotionClaimAllocationEnvelope Finish(Award award,
        IReadOnlyList<(PromotionClaimAllocationRow Row, PromotionClaimFundingShare Share)> shares,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        budget.ChargeWork((long)award.Portions.Count + shares.Count + award.Rounding.Count);
        var allocation = new Dictionary<Guid, (long Minor, int Count)>();
        var seller = new Dictionary<Guid, long>();
        var remaining = new Dictionary<Guid, long>();
        foreach (var p in award.Portions)
        {
            token.ThrowIfCancellationRequested();
            remaining[p.SellerId] = checked(remaining.GetValueOrDefault(p.SellerId) + p.AmountMinor);
        }
        foreach (var (_, share) in shares)
        {
            token.ThrowIfCancellationRequested();
            var prior = allocation.GetValueOrDefault(share.AllocationId);
            allocation[share.AllocationId] = (checked(prior.Minor + share.AmountMinor), checked(prior.Count + 1));
            seller[share.AttributedSellerId] = checked(seller.GetValueOrDefault(share.AttributedSellerId) + share.AmountMinor);
        }
        // Exact original seller attribution, not just whole-award equality.
        Need(seller.All(x => remaining.TryGetValue(x.Key, out var value) && value == x.Value)
            && remaining.All(x => seller.GetValueOrDefault(x.Key) == x.Value));
        var rounding = award.Rounding.ToDictionary(x => x.AllocationId);
        foreach (var r in award.Rounding)
        {
            token.ThrowIfCancellationRequested();
            Need(allocation.GetValueOrDefault(r.AllocationId).Minor == r.AmountMinor);
        }
        foreach (var (row, share) in shares)
        {
            token.ThrowIfCancellationRequested();
            var count = allocation[share.AllocationId].Count;
            // Residual stored in a physical share row only for a single positive
            // seller row. The aggregate remains exactly once in the award.
            Need(row.ResidualMinor == (count == 1 ? (long?)rounding[share.AllocationId].RoundingResidualMinor : null));
        }
        return new(award.Row.Ordinal, award.Row.BenefitId, award.Dimension, award.Row.AmountMinor!.Value,
            award.Row.SnapshotHash, award.Gift, award.Row.CommitmentId, award.CommitmentFingerprint, award.PlanId,
            award.Portions, award.Rounding, Array.AsReadOnly(shares.Select(x => x.Share).ToArray()), award.Detail);
    }

    private static JsonDocument Parse(string payload, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        budget.ChargePayload(payload.Length);
        var bytes = Encoding.UTF8.GetByteCount(payload);
        budget.ChargePayload(checked(2L * bytes - payload.Length)); // parsing and retained detail clone
        token.ThrowIfCancellationRequested();
        var doc = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 64 });
        try { CheckNames(doc.RootElement, budget, token); return doc; }
        catch { doc.Dispose(); throw; }
    }

    private static void CheckNames(JsonElement element, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); budget.ChargeWork(1);
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in element.EnumerateObject())
            {
                budget.ChargeWork(1); Need(names.Add(p.Name)); CheckNames(p.Value, budget, token);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) CheckNames(item, budget, token);
    }

    private static void Header(JsonElement root, PromotionClaimRow claim)
    {
        Need(Int(root, "schema") == 1);
        var policy = root.GetProperty("policy");
        Need(policy.GetProperty("version").GetInt64() == claim.PolicyVersion
            && Text(policy, "fingerprint") == claim.PolicyFingerprint);
    }

    // Never reinterpret a domain numeric enum by casting it to a wire enum.
    // Unsupported/deferred dimensions are not materializable in S16.
    private static PromotionClaimAllocationDimension Map(int domain) => (CampaignRewardCostDimension)domain switch
    {
        CampaignRewardCostDimension.Merchandise => PromotionClaimAllocationDimension.Merchandise,
        CampaignRewardCostDimension.Shipping => PromotionClaimAllocationDimension.Shipping,
        CampaignRewardCostDimension.GiftCost => PromotionClaimAllocationDimension.GiftCost,
        _ => throw new InvalidOperationException("promotion.claim_allocation_unproved")
    };

    private static int Int(JsonElement e, string name) => e.GetProperty(name).GetInt32();
    private static long Minor(JsonElement e, string name)
    {
        var n = e.GetProperty(name).GetInt64(); Need(n >= 0); return n;
    }
    private static string Text(JsonElement e, string name)
    {
        var s = e.GetProperty(name).GetString(); Need(!string.IsNullOrWhiteSpace(s)); return s!;
    }
    private static Guid Id(JsonElement e, string name)
    {
        var id = e.GetProperty(name).GetGuid(); Need(id != Guid.Empty); return id;
    }
    private static Guid? MaybeId(JsonElement e, string name) =>
        e.GetProperty(name).ValueKind == JsonValueKind.Null ? null : Id(e, name);
    private static void Need([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition)
    {
        if (!condition) throw new InvalidOperationException("promotion.claim_allocation_unproved");
    }
}
