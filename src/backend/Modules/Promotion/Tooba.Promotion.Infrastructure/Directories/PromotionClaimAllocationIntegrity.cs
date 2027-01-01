using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

// H1 row-set manifest. The original reserve transaction must durably
// persist this independent evidence together with the rows and reserve receipt.
// Computing a digest over surviving rows on a historical read is NOT proof.
// Pure integrity logic; transaction ownership and authorization are separate.
internal sealed record PromotionClaimAllocationManifest(int SchemaVersion, int RowCount, string Fingerprint);

internal static class PromotionClaimAllocationIntegrity
{
    private const int SchemaVersion = 1;
    private const string Domain = "promotion.claim-allocation-manifest";
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal sealed class PreparedRows
    {
        private readonly Dictionary<PromotionClaimAllocationRow, (string Snapshot, string Hash)> proofs = new(ReferenceEqualityComparer.Instance);

        internal bool Add(PromotionClaimAllocationRow row) => proofs.TryAdd(row, (row.Snapshot, row.SnapshotHash));
        internal int Count => proofs.Count;
        internal bool Matches(PromotionClaimAllocationRow row) =>
            proofs.TryGetValue(row, out var proof) && ReferenceEquals(proof.Snapshot, row.Snapshot)
            && string.Equals(proof.Hash, row.SnapshotHash, StringComparison.Ordinal);
    }

    // Do the potentially large UTF-8 traversal before acquiring any database lock.
    // The private reserve path retains the exact projected row objects; all scalar
    // fields are still validated and hashed from the actual staged rows at capture.
    internal static PreparedRows? PrepareRows(IReadOnlyList<PromotionClaimAllocationRow> rows,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        if (rows is not { Count: > 0 }) return null;
        var prepared = new PreparedRows();
        budget.ChargeWork(rows.Count);
        try
        {
            foreach (var row in rows)
            {
                token.ThrowIfCancellationRequested();
                if (row is null || !PayloadMatches(row, budget, token) || !prepared.Add(row)) return null;
            }
            return prepared;
        }
        catch (EncoderFallbackException) { return null; }
    }

    // Only a fresh original reserve can capture a manifest. The caller must own
    // the actual accepted reserve transaction; state alone is not authority.
    internal static PromotionClaimAllocationManifest? CaptureAtReserve(PromotionClaimRow claim,
        PromotionClaimCampaignRow campaign, PromotionClaimReceipt originalReserveReceipt,
        IReadOnlyList<PromotionClaimAllocationRow> rows, ICampaignCompositionWorkBudget budget, CancellationToken token,
        PreparedRows? prepared = null)
    {
        token.ThrowIfCancellationRequested();
        if (claim is not { Status: "reserved", Version: 1, ConsumedOrderId: null, TerminalAt: null, TerminalReason: null }
            || campaign is not { OrderId: null }) return null;
        return Compute(claim, campaign, originalReserveReceipt, rows, budget, token, prepared);
    }

    // A missing stored manifest, including legacy claims, is never inferred.
    // This is integrity verification only, not a read/terminal/reversal permission.
    // Mutable claim/campaign lifecycle fields are deliberately not hashed.
    internal static bool Matches(PromotionClaimAllocationManifest? stored, PromotionClaimRow claim,
        PromotionClaimCampaignRow campaign, PromotionClaimReceipt originalReserveReceipt,
        IReadOnlyList<PromotionClaimAllocationRow> rows, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (stored is not { SchemaVersion: SchemaVersion, RowCount: > 0 }
            || !CampaignCanonicalWriter.IsFingerprint(stored.Fingerprint)
            || rows is null || rows.Count != stored.RowCount) return false;
        return stored == Compute(claim, campaign, originalReserveReceipt, rows, budget, token);
    }

    private static PromotionClaimAllocationManifest? Compute(PromotionClaimRow claim,
        PromotionClaimCampaignRow campaign, PromotionClaimReceipt receipt,
        IReadOnlyList<PromotionClaimAllocationRow> rows, ICampaignCompositionWorkBudget budget, CancellationToken token,
        PreparedRows? prepared = null)
    {
        token.ThrowIfCancellationRequested();
        if (prepared is not null && prepared.Count != rows?.Count) return null;
        if (!ValidBinding(claim, campaign, receipt) || rows is null || rows.Count == 0) return null;
        try
        {
            using var writer = new CampaignCanonicalWriter(Domain, budget, token);
            writer.Number(SchemaVersion);
            WriteBinding(writer, claim, campaign, receipt);
            var sorted = writer.SortedUnique(rows, x => x.Ordinal, Comparer<int>.Default);
            PromotionClaimAllocationRow? parent = null;
            long shared = 0;
            for (var i = 0; i < sorted.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var row = sorted[i];
                if (row.Ordinal != i || row.ClaimId != claim.ClaimId || row.CampaignId != campaign.CampaignId
                    || row.BenefitId == Guid.Empty || row.SnapshotVersion != 1
                    || !Enum.IsDefined((CampaignRewardCostDimension)row.Dimension) || row.Dimension <= 0
                    || row.AmountMinor is not >= 0 || !(prepared?.Matches(row) ?? PayloadMatches(row, budget, token)))
                    return null;
                if (row.RowKind == "award")
                {
                    if (parent is not null && shared != parent.AmountMinor
                        || row.ParentOrdinal is not null || row.FunderRole is not null || row.ProviderId is not null
                        || row.FundingAllocationId is not null || row.ResidualMinor is not null)
                        return null;
                    parent = row;
                    shared = 0;
                }
                else if (row.RowKind == "share")
                {
                    if (parent is null || row.ParentOrdinal != parent.Ordinal || row.BenefitId != parent.BenefitId
                        || row.Dimension != parent.Dimension || row.AmountMinor is not long shareAmount || shareAmount <= 0
                        || row.FundingAllocationId is not Guid allocation || allocation == Guid.Empty
                        || !ValidFunder(row) || row.QuantityScaled is not null || row.QuantityScale is not null
                        || row.OriginalMinor is not null || row.RemainingMinor is not null
                        || row.ResidualMinor is < 0)
                        return null;
                    shared = checked(shared + shareAmount);
                }
                else return null;
                WriteRow(writer, row);
            }
            if (parent is null || shared != parent.AmountMinor) return null;
            return new(SchemaVersion, sorted.Length, writer.Complete());
        }
        catch (Exception ex) when (ex is ContractOperationException or OverflowException or EncoderFallbackException)
        {
            // Corrupt/invalid material has no manifest. Budget exhaustion and
            // cancellation intentionally propagate; neither produces a partial digest.
            return null;
        }
    }

    private static bool ValidBinding(PromotionClaimRow? claim, PromotionClaimCampaignRow? campaign,
        PromotionClaimReceipt? receipt) =>
        claim is { ClaimId: var claimId, CartId: var cart, CheckoutId: var checkout, OrderIntentId: var intent,
            CartVersion: > 0, PolicyVersion: > 0, Generation: > 0, CurrencyScale: >= 0 and <= 4,
            ActorUserId: Guid actor, CustomerId: Guid customer, GuestBinding: null }
        && claimId != Guid.Empty && cart != Guid.Empty && checkout != Guid.Empty && intent != Guid.Empty
        && actor != Guid.Empty && customer != Guid.Empty
        && claim.Currency is { Length: 3 } && claim.Currency.All(c => c is >= 'A' and <= 'Z')
        && CampaignCanonicalWriter.IsFingerprint(claim.ScopeFingerprint)
        && CampaignCanonicalWriter.IsFingerprint(claim.PlanId)
        && CampaignCanonicalWriter.IsFingerprint(claim.AcceptedFingerprint)
        && CampaignCanonicalWriter.IsFingerprint(claim.PolicyFingerprint)
        && claim.AcceptedFrom <= claim.CreatedAt && claim.CreatedAt < claim.ExpiresAt
        && campaign is { CommercialRevision: > 0, PublicationVersion: > 0, Epoch: > 0 }
        && campaign.ClaimId == claimId && campaign.CampaignId != Guid.Empty && campaign.RevisionId != Guid.Empty
        && campaign.PolicyVersion == claim.PolicyVersion && campaign.PolicyFingerprint == claim.PolicyFingerprint
        && campaign.WindowFrom == claim.AcceptedFrom && campaign.WindowUntil == claim.ExpiresAt
        && CampaignCanonicalWriter.IsFingerprint(campaign.TermsFingerprint)
        && CampaignCanonicalWriter.IsFingerprint(campaign.PayloadHash)
        && CampaignCanonicalWriter.IsFingerprint(campaign.EvidenceHash)
        && receipt is { RejectionCode: null, Claim: { Status: PromotionClaimStatus.Reserved, Version: 1 } original,
            EventId: Guid evt } && evt != Guid.Empty && receipt.OperationId != Guid.Empty
        && receipt.ClaimId == claimId && original.ClaimId == claimId
        && original.CheckoutId == checkout && original.ExpiresAt == claim.ExpiresAt;

    private static void WriteBinding(CampaignCanonicalWriter w, PromotionClaimRow c,
        PromotionClaimCampaignRow p, PromotionClaimReceipt receipt)
    {
        w.Id(c.ClaimId); w.Text(c.ScopeFingerprint); w.Id(c.ActorUserId); w.Id(c.CustomerId); w.Id(c.GuestBinding);
        w.Id(c.CartId); w.Number(c.CartVersion); w.Id(c.CheckoutId); w.Id(c.OrderIntentId);
        w.Text(c.PlanId); w.Text(c.AcceptedFingerprint); w.Number(c.PolicyVersion); w.Text(c.PolicyFingerprint);
        w.Number(c.Generation); w.Text(c.Currency); w.Number(c.CurrencyScale);
        w.Time(c.AcceptedFrom); w.Time(c.CreatedAt); w.Time(c.ExpiresAt);
        w.Id(p.CampaignId); w.Id(p.RevisionId); w.Number(p.CommercialRevision); w.Number(p.PublicationVersion);
        w.Number(p.Epoch); w.Text(p.TermsFingerprint); w.Text(p.PayloadHash); w.Text(p.EvidenceHash);
        w.Number(p.PolicyVersion); w.Text(p.PolicyFingerprint); w.Time(p.WindowFrom); w.Time(p.WindowUntil);
        w.Id(receipt.OperationId); w.Id(receipt.EventId);
        var original = receipt.Claim!;
        w.Number(original.Version); w.Time(original.ExpiresAt);
    }

    private static bool ValidFunder(PromotionClaimAllocationRow row) => row.FunderRole switch
    {
        "platform" => row.ProviderId is null,
        "seller" or "partner" => row.ProviderId is Guid provider && provider != Guid.Empty,
        _ => false
    };

    private static bool PayloadMatches(PromotionClaimAllocationRow row, ICampaignCompositionWorkBudget budget,
        CancellationToken token)
    {
        if (!CampaignCanonicalWriter.IsFingerprint(row.SnapshotHash) || string.IsNullOrEmpty(row.Snapshot))
            return false;
        // UTF-8 has at least one byte per UTF-16 code unit. Charge the lower
        // bound before traversing, then exact remaining bytes before renting.
        budget.ChargePayload(row.Snapshot.Length);
        int count = Utf8.GetByteCount(row.Snapshot);
        budget.ChargePayload(count - row.Snapshot.Length);
        token.ThrowIfCancellationRequested();
        var bytes = ArrayPool<byte>.Shared.Rent(count);
        try
        {
            var written = Utf8.GetBytes(row.Snapshot.AsSpan(), bytes.AsSpan(0, count));
            var actual = Convert.ToHexString(SHA256.HashData(bytes.AsSpan(0, written))).ToLowerInvariant();
            token.ThrowIfCancellationRequested();
            return string.Equals(row.SnapshotHash, actual, StringComparison.Ordinal);
        }
        finally { ArrayPool<byte>.Shared.Return(bytes, clearArray: true); }
    }

    // Explicit stable field order; no CLR reflection, locale, JSON reserialization
    // or raw database row is exposed to another module. The original exact UTF-8
    // snapshot hash and EVERY persisted scalar field are included.
    private static void WriteRow(CampaignCanonicalWriter w, PromotionClaimAllocationRow r)
    {
        w.Id(r.ClaimId); w.Id(r.CampaignId); w.Number(r.Ordinal); w.Text(r.RowKind); w.Number(r.ParentOrdinal);
        w.Id(r.BenefitId); w.Id(r.ComponentId); w.Id(r.LineId); w.Id(r.ShipmentGroupId); w.Id(r.CommitmentId);
        w.Number(r.Dimension); w.Number(r.AmountMinor); w.Number(r.QuantityScaled); w.Number(r.QuantityScale);
        w.Number(r.OriginalMinor); w.Number(r.RemainingMinor); w.Text(r.FunderRole); w.Id(r.ProviderId);
        w.Id(r.FundingAllocationId); w.Number(r.ResidualMinor); w.Number(r.SnapshotVersion); w.Text(r.SnapshotHash);
    }
}
