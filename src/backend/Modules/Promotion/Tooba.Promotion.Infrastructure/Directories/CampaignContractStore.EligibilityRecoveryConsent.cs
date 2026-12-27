using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    private async Task<bool> VerifyRecoveryConsentAsync(CommercialCampaign campaign, CampaignContractRevision revision,
        CampaignContractDocument document, string scopeMaterial, ToobaEdition installation, CancellationToken token)
    {
        var snapshot = await db.Set<CampaignConsentScopeSnapshot>().AsNoTracking()
            .SingleOrDefaultAsync(s => s.RevisionId == revision.RevisionId, token);
        if (installation != ToobaEdition.Marketplace || campaign.SellerPartyId is not null)
            return snapshot is null;
        if (snapshot is null || snapshot.TermsFingerprint != revision.TermsFingerprint
            || snapshot.ScopeMaterial != scopeMaterial) return false;
        var metadata = CampaignConsentScopeStore.ReadMetadata(snapshot);
        if (!CampaignConsentScopeStore.HasCompleteConditions(metadata.Conditions, scopeMaterial, revision.Currency)) return false;

        // The S11 frozen participation memberships, when present, are stronger than counts.
        var references = metadata.Groups.SelectMany(g => g.Selections ?? []).ToArray();
        var setIds = references.Select(s => s.SelectionSetId).ToArray();
        var sets = await db.Set<PromotionConditionSelectionSet>().AsNoTracking()
            .Where(s => setIds.Contains(s.SelectionSetId)).ToDictionaryAsync(s => s.SelectionSetId, token);
        if (references.Any(r => !sets.TryGetValue(r.SelectionSetId, out var set) || set.Revision != r.SetRevision
            || set.NodeId != r.NodeId || set.MemberCount != r.MemberCount)) return false;
        var source = db.Set<PromotionConditionMember>().AsNoTracking().Where(m => setIds.Contains(m.SelectionSetId));
        var frozen = db.Set<CampaignConsentScopeMember>().AsNoTracking().Where(m => m.RevisionId == revision.RevisionId);
        if (await source.AnyAsync(m => !frozen.Any(f => f.SelectionSetId == m.SelectionSetId
                && f.ReferenceId == m.ReferenceId), token)
            || await frozen.AnyAsync(f => !source.Any(m => m.SelectionSetId == f.SelectionSetId
                && m.ReferenceId == f.ReferenceId), token)) return false;

        // Do not require fields that did not yet exist in older S11 confirmations. If an exact
        // digest is present, however, it MUST match, including authored customer membership.
        if (metadata.ConditionSemanticFingerprint is null && metadata.SemanticTermsFingerprint is null) return true;
        var semantic = await ReadConditionSemanticFingerprintAsync(campaign.CampaignId, token);
        if (metadata.ConditionSemanticFingerprint is { } expectedConditions && semantic.Conditions != expectedConditions)
            return false;
        if (metadata.SemanticTermsFingerprint is not { } expectedTerms) return true;
        var customer = await ReadCustomerSemanticFingerprintAsync(campaign.CampaignId, token);
        string? authored = null;
        await ReadDocumentAsync(revision, token, verifyFingerprint: true, verifiedScopeMaterial: scopeMaterial,
            semanticScopeMaterial: $"scope-semantic-v1|{semantic.Rules}|{customer}",
            captureSemanticFingerprint: value => authored = value);
        if (authored is null) return false;

        // Reconstruct only the original commitment order from persisted document IDs. No new price,
        // currency scale, seller agreement, or replacement commitment is calculated.
        var commitments = await db.Set<CampaignGiftCommitment>().AsNoTracking()
            .Where(c => c.RevisionId == revision.RevisionId).ToArrayAsync(token);
        var shares = await db.Set<CampaignGiftCommitmentShare>().AsNoTracking()
            .Where(s => s.RevisionId == revision.RevisionId).ToArrayAsync(token);
        var byRow = commitments.ToDictionary(c => (c.BenefitId, c.GiftItemId, c.TierGiftId));
        var ordered = new List<CampaignGiftCommitment>();
        foreach (var benefit in document.Benefits)
        {
            foreach (var row in benefit.GiftItems)
            {
                if (!byRow.TryGetValue((benefit.BenefitId, row.RowId, null), out var found)) return false;
                ordered.Add(found);
            }
            foreach (var tier in benefit.Tiers)
                foreach (var row in tier.Gifts)
                {
                    if (!byRow.TryGetValue((benefit.BenefitId, null, row.RowId), out var found)) return false;
                    ordered.Add(found);
                }
        }
        if (ordered.Count != commitments.Length || ordered.Select(c => c.CommitmentId).Distinct().Count() != commitments.Length
            || shares.Any(s => !commitments.Any(c => c.CommitmentId == s.CommitmentId))) return false;
        return CompareFrozenCommitmentTerms(authored, ordered, shares, metadata.CurrencyDecimalPlaces) == expectedTerms;
    }
}
