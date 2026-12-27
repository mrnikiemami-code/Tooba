using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Infrastructure.Directories;

// S13 composes the SAME S12 request-local pipeline; neither a nested handler nor an independent cart read.
// Later math must be performed before FinalizeCartAsync, then stale candidates discarded.
internal sealed class CampaignRewardBatchReader(CampaignCartEligibilityReader eligibility,
    CampaignRewardSnapshotReader rewards) : ICampaignRewardBatchReader
{
    public async Task<CampaignRewardBatchPreparation> ReadAsync(Guid cartId, Guid? authenticatedUserId,
        string? guestSecret, CampaignSelectedPaymentMethod? selectedPayment, CancellationToken token)
    {
        var prepared = await eligibility.PrepareCartAsync(cartId, authenticatedUserId, guestSecret, token, selectedPayment);
        var snapshots = await rewards.ReadAsync(prepared, token);
        var verified = await eligibility.FinalizeCartAsync(prepared, token,
            snapshots.ToDictionary(x => x.Key, x => x.Value.PayloadHash));
        var candidates = verified.Decisions.Select(d =>
        {
            if (d.Eligible != true) return new CampaignRewardCandidatePreparation(d,
                d.Eligible == false ? "NOT_ELIGIBLE" : d.Reason, null, null);
            if (!snapshots.TryGetValue(d.RevisionId, out var read)
                || read.Terms.PromotionId != d.PromotionId || read.Terms.PromotionVersionId != d.VersionId
                || read.Terms.RuleVersion != d.RuleVersion || read.Terms.TermsFingerprint != d.TermsFingerprint)
                return new(d, "RECONFIRM_REQUIRED", null, null);
            return new(d, "PREPARED_NOT_CALCULATED", read.Terms, read.PayloadHash);
        }).ToArray();
        return new(verified, candidates);
    }
}
