namespace Tooba.Promotion.Domain.ValueObjects;

// Distinct signed pre-acceptance material. A Checkout or OrderIntent identity
// is neither supplied nor manufactured by the quote path.
internal sealed record CampaignQuoteOwnerEvidence(bool Complete, CampaignEconomicReadWindow Window,
    CampaignPlanSubject Subject, string RequestFingerprint, string ApprovalReference, string PartitionVersion,
    string InvocationBaselineFingerprint, CampaignAcceptedTtl Ttl, CampaignAcceptedPayment Payment,
    Guid? ProtectedCouponReference, IReadOnlyList<CampaignAcceptedPublication> Publications,
    IReadOnlyList<CampaignPlanConsent> Consents, IReadOnlyList<CampaignAcceptedProof> Proofs,
    IReadOnlyList<CampaignAcceptedReversal> Reversals);

internal sealed record CampaignQuoteCalculation(CampaignCompositionStatus Status,
    string? ProposalId = null, string? MaterialFingerprint = null, CampaignSelectedCompositionEvaluation? Selection = null);
