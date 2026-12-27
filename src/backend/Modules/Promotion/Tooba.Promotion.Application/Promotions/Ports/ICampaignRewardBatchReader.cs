using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Server-only prepared economics and verified S12 decisions, not an award or checkout quote.</summary>
public sealed record CampaignRewardCandidatePreparation(CampaignCartEligibilityDecision Eligibility,
    string Status, CampaignRewardSnapshotTerms? Terms, string? PayloadHash,
    CampaignRewardCandidateFacts? Facts = null);

/// <summary>Non-economic reward inputs from one cart version and exact owner facts.</summary>
public sealed record CampaignRewardBatchPreparation(CampaignCartEligibilityPreview Eligibility,
    IReadOnlyList<CampaignRewardCandidatePreparation> Candidates);

/// <summary>Internal use case; customer identity is resolved by the MediatR handler.</summary>
public interface ICampaignRewardBatchReader
{
    /// <summary>Prepares version-bound terms once without recomputing S12 or granting a reward.</summary>
    Task<CampaignRewardBatchPreparation> ReadAsync(Guid cartId, Guid? authenticatedUserId, string? guestSecret,
        CampaignSelectedPaymentMethod? selectedPayment, CancellationToken token);
}
