using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    private async Task FreezeRewardAsync(CampaignContractRevision revision, EligibilitySnapshotMaterial eligibility,
        CampaignContractDocument document, IReadOnlyList<CampaignGiftCommitment> gifts,
        IReadOnlyList<CampaignGiftCommitmentShare> shares, int? consentCurrencyScale, CancellationToken token)
    {
        // Legacy/no-rule or ambiguous multi-rule history is retained but must never be executable.
        if (eligibility.Rules.Length != 1 || eligibility.HasNonCanonicalRules) return;
        var scale = consentCurrencyScale ?? gifts.FirstOrDefault()?.CurrencyDecimalPlaces
            ?? await ReadActiveCurrencyScaleAsync(revision.Currency, token);
        if (scale is not (>= 0 and <= 4)) throw ConfirmRejected();
        var expected = BuildReward(revision, eligibility, document, gifts, shares, scale.Value);
        var existing = await ReadRewardSnapshotAsync(revision.RevisionId, token);
        await PersistRewardAsync(expected, existing, token);
    }

    private static CampaignRewardSnapshot BuildReward(CampaignContractRevision revision, EligibilitySnapshotMaterial eligibility,
        CampaignContractDocument document, IReadOnlyList<CampaignGiftCommitment> gifts,
        IReadOnlyList<CampaignGiftCommitmentShare> shares, int scale)
    {
        if (eligibility.Header.RevisionId != revision.RevisionId
            || eligibility.Header.TermsFingerprint != revision.TermsFingerprint || eligibility.Header.RuleCount != 1
            || eligibility.Rules.Length != 1 || eligibility.HasNonCanonicalRules || document.Currency != revision.Currency)
            throw ScopeRejected();
        var rule = eligibility.Rules[0];
        if (rule.RevisionId != revision.RevisionId || gifts.Any(g => g.RevisionId != revision.RevisionId
            || g.CurrencyDecimalPlaces != scale || g.CustomerChargeMinor != 0 || g.CommittedAt != revision.ConfirmedAt)
            || shares.Any(s => s.RevisionId != revision.RevisionId))
            throw ScopeRejected();
        var ids = gifts.Select(g => g.CommitmentId).ToHashSet();
        if (ids.Count != gifts.Count || shares.Any(s => !ids.Contains(s.CommitmentId))) throw ScopeRejected();
        var grouped = shares.ToLookup(s => s.CommitmentId);
        var terms = new CampaignRewardSnapshotTerms(CampaignRewardSnapshotCodec.Format,
            CampaignRewardSnapshotCodec.Algorithm, revision.CampaignId, revision.RevisionId, revision.SellerPartyId,
            revision.TermsFingerprint, rule.PromotionId, rule.PromotionVersionId, rule.VersionNumber,
            scale, document with { Limits = document.Limits is { } limits ? limits with { CouponCode = null } : null },
            !string.IsNullOrWhiteSpace(document.Limits?.CouponCode),
            gifts.OrderBy(g => g.CommitmentId).Select(g => new CampaignRewardGiftCommitment(
                g.CommitmentId, g.BenefitId, g.GiftItemId, g.TierGiftId, g.RowKind, g.ReferenceOfferId,
                g.BundleId, g.BundleRevision, g.Quantity, g.SupplierPartyId, g.Authority, g.PlanId,
                g.Market, g.Currency, scale, g.SalesChannel, g.PriceId, g.UnitPriceMinor, g.TotalMinor, g.CommittedAt,
                grouped[g.CommitmentId].OrderBy(s => s.AllocationOrder).Select(s => new CampaignRewardGiftShare(
                    s.ShareId, s.AllocationId, s.AllocationOrder, s.PartyType, s.PartyId, s.ShareBps, s.ShareAmountMinor))
                    .ToArray())).ToArray());
        return CampaignRewardSnapshotCodec.Encode(terms);
    }

    // This receipt distinguishes a known missing row from an absent lookup and is
    // produced and consumed only inside the owning confirmation/recovery transaction.
    private sealed record RewardSnapshotRead(Guid RevisionId, CampaignRewardSnapshot? Existing);

    private async Task<RewardSnapshotRead> ReadRewardSnapshotAsync(Guid revisionId, CancellationToken token)
    {
        if (db.Database.IsRelational() && db.Database.CurrentTransaction is null) throw ScopeRejected();
        var existing = await db.Set<CampaignRewardSnapshot>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.RevisionId == revisionId, token);
        return new(revisionId, existing);
    }

    private async Task PersistRewardAsync(CampaignRewardSnapshot row, RewardSnapshotRead read, CancellationToken token)
    {
        if ((db.Database.IsRelational() && db.Database.CurrentTransaction is null) || read.RevisionId != row.RevisionId)
            throw ScopeRejected();
        if (read.Existing is { } existing)
        {
            if (existing.RevisionId != row.RevisionId || existing.CampaignId != row.CampaignId
                || existing.TermsFingerprint != row.TermsFingerprint
                || existing.Format != row.Format || existing.Algorithm != row.Algorithm
                || existing.PayloadHash != row.PayloadHash || existing.Payload != row.Payload) throw ScopeRejected();
            return;
        }
        db.Add(row);
        await db.SaveChangesAsync(token);
    }

    // Recovery has already verified the exact S11 material and S12 identity in the same transaction.
    // A pre-S13 giftless, non-participating revision has no historical scale proof. Do not use today's registry.
    private async Task<bool> RecoverRewardAsync(CampaignContractRevision revision, EligibilitySnapshotMaterial eligibility,
        CampaignContractDocument document, CancellationToken token)
    {
        if (eligibility.Rules.Length != 1 || eligibility.HasNonCanonicalRules) return false;
        var read = await ReadRewardSnapshotAsync(revision.RevisionId, token);
        var existing = read.Existing;
        var gifts = await db.Set<CampaignGiftCommitment>().AsNoTracking()
            .Where(g => g.RevisionId == revision.RevisionId).ToArrayAsync(token);
        var shares = await db.Set<CampaignGiftCommitmentShare>().AsNoTracking()
            .Where(s => s.RevisionId == revision.RevisionId).ToArrayAsync(token);
        var consent = await db.Set<CampaignConsentScopeSnapshot>().AsNoTracking()
            .SingleOrDefaultAsync(s => s.RevisionId == revision.RevisionId, token);
        var scale = consent is null ? null : CampaignConsentScopeStore.ReadMetadata(consent).CurrencyDecimalPlaces;
        scale ??= gifts.FirstOrDefault()?.CurrencyDecimalPlaces;
        if (existing is not null)
        {
            var verified = CampaignRewardSnapshotCodec.Decode(existing) ?? throw ScopeRejected();
            if (scale is not null && scale != verified.CurrencyScale) throw ScopeRejected();
            scale = verified.CurrencyScale;
        }
        if (scale is not (>= 0 and <= 4)) return false;
        var expected = BuildReward(revision, eligibility, document, gifts, shares, scale.Value);
        await PersistRewardAsync(expected, read, token);
        return true;
    }
}
