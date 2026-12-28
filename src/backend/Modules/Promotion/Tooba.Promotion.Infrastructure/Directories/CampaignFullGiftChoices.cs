using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

// Immutable request-local index. Revision and benefit, not a row/offer alone, identify a choice.
internal sealed class CampaignFullGiftChoices
{
    private readonly Dictionary<Guid, Dictionary<Guid, CampaignRewardGiftChoiceRequest>> byRevision = new();
    private static readonly IReadOnlyDictionary<Guid, CampaignRewardGiftChoiceRequest> Empty =
        new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, CampaignRewardGiftChoiceRequest>(
            new Dictionary<Guid, CampaignRewardGiftChoiceRequest>());
    private int count;

    private CampaignFullGiftChoices() { }

    internal IReadOnlyDictionary<Guid, CampaignRewardGiftChoiceRequest> ForRevision(Guid revision) =>
        byRevision.TryGetValue(revision, out var selections) ? selections : Empty;

    internal static bool TryCreate(IReadOnlyList<CheckoutGiftSelection>? selections,
        CampaignRewardWorkBudget budget, CancellationToken token, out CampaignFullGiftChoices? result)
    {
        result = null;
        var index = new CampaignFullGiftChoices();
        if (selections is null) { result = index; return true; }
        var length = selections.Count;
        // Charge before allocating/copying any caller-controlled collection. No truncation.
        budget.ChargeWork(4L * length);
        for (var i = 0; i < length; i++)
        {
            token.ThrowIfCancellationRequested();
            var s = selections[i];
            if (s is null || s.CampaignId == Guid.Empty || s.RevisionId == Guid.Empty || s.BenefitId == Guid.Empty
                || s.RowId == Guid.Empty || s.EffectiveCommitmentId == Guid.Empty || !Fingerprint(s.TermsFingerprint)
                || s.CompositionFingerprint is not null && !Fingerprint(s.CompositionFingerprint))
                return false;
            budget.ChargePayload(80L + 64 + (s.CompositionFingerprint?.Length ?? 0));
            if (!index.byRevision.TryGetValue(s.RevisionId, out var benefits))
                index.byRevision.Add(s.RevisionId, benefits = new());
            var request = new CampaignRewardGiftChoiceRequest(s.CampaignId, s.RevisionId, s.TermsFingerprint,
                s.BenefitId, Array.AsReadOnly(new[] { new CampaignRewardGiftChoiceSelection(s.RowId,
                    s.EffectiveCommitmentId, s.CompositionFingerprint) }));
            if (!benefits.TryAdd(s.BenefitId, request)) return false;
            index.count++;
        }
        result = index;
        return true;
    }

    internal bool MatchesCandidate(Guid revision, IReadOnlyList<CampaignRewardGiftChoiceProposal> choices)
    {
        var requests = ForRevision(revision);
        var seen = new HashSet<Guid>();
        foreach (var choice in choices)
        {
            if (!seen.Add(choice.BenefitId)) return false;
            if (!requests.TryGetValue(choice.BenefitId, out var request))
            {
                if (choice.Status == CampaignRewardGiftChoiceStatus.Selected) return false;
                continue;
            }
            if (choice.Status != CampaignRewardGiftChoiceStatus.Selected
                || !CampaignRewardBatchReader.ChoiceSelectionMatchesRequest([choice], request)) return false;
        }
        return requests.Keys.All(seen.Contains);
    }

    // Cross-candidate consumption fence: a missing, ineligible, changed or duplicate
    // requested revision/benefit is never accepted as a successful smaller selection map.
    internal bool MatchesBatch(IReadOnlyList<CampaignRewardCandidatePreparation> candidates, CancellationToken token)
    {
        var seen = new HashSet<(Guid Revision, Guid Benefit)>();
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            foreach (var choice in candidate.GiftChoiceProposals ?? [])
            {
                if (choice.Status != CampaignRewardGiftChoiceStatus.Selected) continue;
                if (candidate.Eligibility.Eligible != true || candidate.Terms is null
                    || candidate.Eligibility.RevisionId != choice.RevisionId
                    || !ForRevision(choice.RevisionId).TryGetValue(choice.BenefitId, out var request)
                    || !CampaignRewardBatchReader.ChoiceSelectionMatchesRequest([choice], request)
                    || !seen.Add((choice.RevisionId, choice.BenefitId))) return false;
            }
        }
        return seen.Count == count;
    }

    private static bool Fingerprint(string? value) =>
        value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
