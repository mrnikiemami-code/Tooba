using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

// No second pricing or funding allocator. A parent award groups the exact actual attribution
// of one benefit/dimension (one row for each gift commitment); shares retain the original
// funding attribution. Never split a rounded share over paid lines or reround it per seller.
internal static class PromotionClaimAllocationProjection
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private sealed record Residual(Guid AllocationId, int ShareBps, long AmountMinor, long RoundingResidualMinor);
    private sealed record Portion(long Minor, Guid SellerId, Guid? LineId, Guid? PriceId, Guid? TierId,
        Guid? ComponentId, Guid? GroupId, Guid? GiftRowId);

    internal static IReadOnlyList<PromotionClaimAllocationRow>? Project(Guid claimId, CampaignAcceptedPlanReceipt receipt,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (claimId == Guid.Empty || receipt is not { Revalidated: true, ClaimEvidence: not null }
            || receipt.Winner.CandidateIds is not { Count: 1 }) return null;
        try
        {
            return ProjectCore(claimId, receipt, budget, token);
        }
        catch (CampaignCompositionBudgetExceededException) { throw; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            return null; // no partially projected monetary commitment
        }
    }

    private static IReadOnlyList<PromotionClaimAllocationRow> ProjectCore(Guid claimId, CampaignAcceptedPlanReceipt receipt,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var candidate = receipt.Winner.CandidateIds[0];
        var evidence = receipt.ClaimEvidence!;
        var cost = receipt.Winner.Calculation.Calculation;
        var deferred = cost.Calculation;
        var shipping = deferred.ShippingPhase;
        var gift = shipping.GiftPhase;
        var merchandise = gift.Merchandise;
        Need(cost.Campaigns.Count == 1 && cost.Campaigns[0].Id == candidate);
        var campaign = cost.Campaigns[0];
        budget.ChargeWork((long)merchandise.Steps.Count + gift.Gifts.Count + shipping.Shipping.Count
            + deferred.Deferred.Count + evidence.Resources.Count + evidence.Reversals.Count + evidence.GiftFulfillment.Count
            + campaign.Benefits.Count);
        var moneyIndex = merchandise.Steps.ToDictionary(x => x.Id);
        var giftIndex = gift.Gifts.ToDictionary(x => x.Id);
        var shippingIndex = shipping.Shipping.ToDictionary(x => x.Id);
        var deferredIndex = deferred.Deferred.ToDictionary(x => x.Id);
        var resources = evidence.Resources.ToDictionary(x => x.Key);
        var routes = evidence.Reversals.ToDictionary(x => (x.RevisionId, x.PlanId, x.AllocationId,
            x.Dimension, x.PartyType, x.ProviderId, x.AttributedSellerId));
        var fulfillment = evidence.GiftFulfillment.ToLookup(x => x.EffectiveCommitmentId);
        var rows = new List<PromotionClaimAllocationRow>();
        var benefits = new HashSet<Guid>();
        long total = 0;
        // Preserve the selected canonical benefit and share ordering; ordinal is a durable
        // parent key, not a discount application priority.
        foreach (var benefit in campaign.Benefits)
        {
            token.ThrowIfCancellationRequested();
            var id = benefit.Cost.Id;
            Need(id.CandidateId == candidate && id.BenefitId != Guid.Empty && benefits.Add(id.BenefitId));
            var v = benefit.Cost.Vector;
            Need(v.MerchandiseMinor is >= 0 && v.ShippingMinor is >= 0 && v.GiftCostMinor is >= 0
                && v.DeferredCreditMinor is >= 0 && v.LoyaltyPoints == 0);
            var plan = benefit.AuthoredPlan;
            Need(plan is not null && plan.Allocations is not null && plan.PlanId != Guid.Empty);
            budget.ChargeWork((long)benefit.Cost.Portions.Count + benefit.Funding.Shares.Count + plan.Allocations.Count);
            var portions = benefit.Cost.Portions.ToLookup(x => (x.Dimension, x.Gift?.RowId));
            var shares = benefit.Funding.Shares.ToLookup(x => (x.Dimension, x.GiftRowId));
            var allocations = plan.Allocations.ToDictionary(x => x.AllocationId);
            var handled = new HashSet<(CampaignRewardCostDimension, Guid?)>();

            object[] Slices(IReadOnlyList<CampaignSelectedQuantitySlice> input)
            {
                budget.ChargeWork(input.Count);
                return input.Select(x =>
                {
                    token.ThrowIfCancellationRequested();
                    Need(resources.TryGetValue(x.Key, out var proof) && proof.Scale == x.Scale
                        && x.OffsetScaled >= 0 && x.QuantityScaled > 0
                        && x.OffsetScaled <= proof.QuantityScaled - x.QuantityScaled);
                    return (object)new { slice = x, authority = proof };
                }).ToArray();
            }

            void Award(CampaignRewardCostDimension dimension, Guid? giftRowId, long amount,
                object detail, Guid? commitment = null, long? quantity = null, int? scale = null,
                Guid? line = null, Guid? component = null, Guid? group = null, long? original = null, long? remaining = null)
            {
                token.ThrowIfCancellationRequested();
                var key = (dimension, giftRowId);
                Need(amount >= 0 && handled.Add(key));
                var actualPortions = portions[key].ToArray();
                var actualShares = shares[key].ToArray();
                budget.ChargeWork((long)actualPortions.Length + actualShares.Length + allocations.Count);
                Need(actualPortions.All(x => x.Minor >= 0 && x.SellerPartyId != Guid.Empty)
                    && actualPortions.Sum(x => x.Minor) == amount
                    && actualShares.All(x => x.Minor >= 0 && x.PlanId == plan.PlanId
                        && allocations.ContainsKey(x.AllocationId))
                    && actualShares.Sum(x => x.Minor) == amount);
                var aggregate = actualShares.GroupBy(x => x.AllocationId).ToDictionary(g => g.Key, g => g.Sum(x => x.Minor));
                var positiveCounts = actualShares.Where(x => x.Minor > 0).GroupBy(x => x.AllocationId)
                    .ToDictionary(g => g.Key, g => g.Count());
                var residuals = new List<Residual>(allocations.Count);
                var residualById = new Dictionary<Guid, long>();
                foreach (var a in plan.Allocations)
                {
                    var bps = a.ShareBps ?? 10000;
                    Need(bps is >= 0 and <= 10000);
                    var allocated = aggregate.GetValueOrDefault(a.AllocationId);
                    long residual = allocated - (long)((Int128)amount * bps / 10000);
                    Need(residual is >= 0 and <= 1);
                    residuals.Add(new(a.AllocationId, bps, allocated, residual));
                    residualById.Add(a.AllocationId, residual);
                }
                var parent = rows.Count;
                var award = new PromotionClaimAllocationRow
                {
                    ClaimId = claimId, CampaignId = candidate.CampaignId, Ordinal = parent, RowKind = "award",
                    BenefitId = id.BenefitId, Dimension = (int)dimension, AmountMinor = amount,
                    CommitmentId = commitment, QuantityScaled = quantity, QuantityScale = scale, LineId = line,
                    ComponentId = component, ShipmentGroupId = group, OriginalMinor = original, RemainingMinor = remaining,
                    SnapshotVersion = 1, Snapshot = "", SnapshotHash = ""
                };
                SetSnapshot(award, new
                {
                    schema = 1, campaign = candidate, benefitId = id.BenefitId, dimension, giftRowId,
                    currency = receipt.Header.Currency, currencyScale = receipt.Header.CurrencyScale,
                    policy = receipt.Header.Policy, acceptedFingerprint = receipt.Hashes.PlanFingerprint,
                    commitmentFingerprint = receipt.Winner.CommitmentFingerprint,
                    portions = actualPortions.Select(x => new Portion(x.Minor, x.SellerPartyId, x.LineId, x.PriceId,
                        x.TierId, x.ComponentId, x.Shipping?.GroupId, x.Gift?.RowId)).ToArray(),
                    authoredPlan = plan, aggregateRounding = residuals, detail
                }, budget, token);
                rows.Add(award);
                total = checked(total + amount);
                foreach (var share in actualShares)
                {
                    token.ThrowIfCancellationRequested();
                    if (share.Minor == 0) continue; // no positive financial obligation
                    Need(routes.TryGetValue((candidate.RevisionId, share.PlanId, share.AllocationId,
                        share.Dimension, share.PartyType, share.ProviderPartyId, share.AttributedSellerPartyId), out var reversal));
                    var row = new PromotionClaimAllocationRow
                    {
                        ClaimId = claimId, CampaignId = candidate.CampaignId, Ordinal = rows.Count,
                        ParentOrdinal = parent, RowKind = "share", BenefitId = id.BenefitId, Dimension = (int)dimension,
                        AmountMinor = share.Minor, CommitmentId = share.EffectiveCommitmentId,
                        FunderRole = share.PartyType, ProviderId = share.ProviderPartyId, FundingAllocationId = share.AllocationId,
                        // Residual is an aggregate allocation fact; never duplicate it across seller-attributed rows.
                        ResidualMinor = positiveCounts[share.AllocationId] == 1 ? residualById[share.AllocationId] : null,
                        SnapshotVersion = 1, Snapshot = "", SnapshotHash = ""
                    };
                    SetSnapshot(row, new { schema = 1, policy = receipt.Header.Policy, actualShare = share, reversal },
                        budget, token);
                    rows.Add(row);
                }
            }

            moneyIndex.Remove(id, out var money);
            if (money is not null)
            {
                budget.ChargeWork(money.Lines.Count);
                var lines = money.Lines.Where(l => l.DiscountMinor > 0 || l.ConsumedQuantityScaled > 0).ToArray();
                Need(money.DiscountMinor == v.MerchandiseMinor && lines.Sum(l => l.DiscountMinor) == money.DiscountMinor);
                if (money.DiscountMinor > 0 || lines.Length > 0 || money.QuantitySlices.Count > 0)
                {
                    var one = lines.Length == 1 ? lines[0] : null;
                    var pack = money.EconomicBundle?.Calculation;
                    Award(CampaignRewardCostDimension.Merchandise, null, money.DiscountMinor, new
                    {
                        family = money.Family, lines, quantitySlices = Slices(money.QuantitySlices),
                        setPriceGroups = money.SetPrice?.Calculation?.Groups.Select(g => new { g.TargetId, g.SellerId, g.PriceId, g.OfferId, g.Bundle,
                            g.Selection.QuantityPrecision, g.Selection.StepScaled, g.Selection.ConsumedQuantityScaled,
                            g.Selection.BaseUnitMinor, g.Selection.SpecialUnitMinor }).ToArray(),
                        economicBundle = pack is null ? null : new { pack.Key, pack.SellerId, pack.CompositionFingerprint,
                            pack.SelectedCompleteUnits, pack.SpecialPriceMinor, pack.SpecialTotalMinor,
                            components = pack.Components.Select(x => new { x.OfferId, x.PriceId, x.QuantityPrecision,
                                x.RequiredQuantityScaled, x.ConsumedQuantityScaled, x.DiscountMinor }).ToArray() },
                        tierComponents = money.Tier?.Calculation?.ComponentLines
                    }, quantity: one is { ConsumedQuantityScaled: > 0 } ? one.ConsumedQuantityScaled : null,
                        scale: one is { ConsumedQuantityScaled: > 0 } ? one.QuantityPrecision : null,
                        line: one?.LineId, original: one?.PreBenefitMinor, remaining: one?.RemainingMinor);
                }
            }
            else Need(v.MerchandiseMinor == 0);

            giftIndex.Remove(id, out var gifts);
            if (gifts is not null)
            {
                var calc = gifts.Recalculation.Calculation;
                Need(calc.ProposedCostMinor == v.GiftCostMinor && calc.Rows.Sum(x => x.ProposedCostMinor) == calc.ProposedCostMinor);
                var first = true;
                budget.ChargeWork(calc.Rows.Count);
                foreach (var row in calc.Rows)
                {
                    token.ThrowIfCancellationRequested();
                    Need(row.Components.Count > 0 && row.EffectiveCommitmentId != Guid.Empty && row.ProposedQuantity > 0);
                    var precision = row.RowKind == "bundle" ? 0 : row.Components[0].QuantityPolicy.DecimalPlaces;
                    var scaled = Scaled(row.ProposedQuantity, precision);
                    var ownerComponents = fulfillment[row.EffectiveCommitmentId].ToArray();
                    Need(ownerComponents.Length == row.Components.Count);
                    Award(CampaignRewardCostDimension.GiftCost, row.RowId, row.ProposedCostMinor, new
                    {
                        row, fulfillment = ownerComponents,
                        // Shared benefit-level resource slices are recorded once, not once per gift row.
                        includesBenefitSlices = first,
                        paidSlices = first ? Slices(gifts.PaidSlices) : Array.Empty<object>(),
                        grantSlices = first ? Slices(gifts.GrantSlices) : Array.Empty<object>()
                    }, commitment: row.EffectiveCommitmentId, quantity: scaled, scale: precision);
                    first = false;
                }
            }
            else Need(v.GiftCostMinor == 0);

            shippingIndex.Remove(id, out var ship);
            if (ship is not null)
            {
                var calc = ship.Proposal.Calculation;
                Need(calc is not null && calc.DiscountMinor == v.ShippingMinor);
                var groups = calc!.Groups.Where(x => x.DiscountMinor > 0).ToArray();
                Need(groups.Sum(x => x.DiscountMinor) == calc.DiscountMinor);
                if (calc.DiscountMinor > 0 || ship.ShipmentSlices.Count > 0)
                {
                    var one = groups.Length == 1 ? groups[0] : null;
                    Award(CampaignRewardCostDimension.Shipping, null, calc.DiscountMinor,
                        new { groups, shipmentSlices = Slices(ship.ShipmentSlices) },
                        group: one?.Charge.GroupId, original: one?.Charge.ChargeMinor,
                        remaining: one is not null ? one.Charge.ChargeMinor - one.DiscountMinor : null);
                }
            }
            else Need(v.ShippingMinor == 0);

            deferredIndex.Remove(id, out var grant);
            if (grant is not null)
            {
                Need((grant.Credit?.AwardMinor ?? 0) == v.DeferredCreditMinor
                    && (grant.Loyalty?.AwardPoints ?? 0) == 0);
                if (grant.Credit is { AwardMinor: > 0 } credit)
                    Award(CampaignRewardCostDimension.DeferredCredit, null, credit.AwardMinor,
                        new { net = grant.Net, credit = grant.Credit, grantSlices = Slices(grant.GrantSlices) });
                else Need(grant.GrantSlices.Count == 0);
            }
            else Need(v.DeferredCreditMinor == 0);

            Need(portions.All(g => handled.Contains(g.Key) || g.All(x => x.Minor == 0))
                && shares.All(g => handled.Contains(g.Key) || g.All(x => x.Minor == 0)));
        }
        Need(moneyIndex.Count == 0 && giftIndex.Count == 0 && shippingIndex.Count == 0 && deferredIndex.Count == 0
            && rows.Count > 0 && total == campaign.TotalCostMinor && total == cost.TotalCostMinor);
        return Array.AsReadOnly(rows.ToArray());
    }

    private static long Scaled(decimal value, int scale)
    {
        Need(scale is >= 0 and <= 9);
        for (var i = 0; i < scale; i++) value = checked(value * 10);
        Need(value == decimal.Truncate(value) && value > 0 && value <= long.MaxValue);
        return (long)value;
    }

    private static void Need([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition)
    {
        if (!condition) throw new InvalidOperationException("promotion.claim_allocation_unproved");
    }

    private static void SetSnapshot(PromotionClaimAllocationRow row, object snapshot,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        using var stream = new SnapshotStream(budget, token);
        JsonSerializer.Serialize(stream, snapshot, snapshot.GetType(), Json);
        var bytes = stream.Finish();
        row.Snapshot = Encoding.UTF8.GetString(bytes);
        row.SnapshotHash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    // Charge bytes before the buffer grows; serialize once per durable row, outside locks.
    private sealed class SnapshotStream(ICampaignCompositionWorkBudget budget, CancellationToken token) : Stream
    {
        private readonly MemoryStream inner = new();
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            token.ThrowIfCancellationRequested(); budget.ChargePayload(buffer.Length); inner.Write(buffer);
        }
        internal byte[] Finish()
        {
            budget.ChargePayload(2L * inner.Length); return inner.ToArray();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
