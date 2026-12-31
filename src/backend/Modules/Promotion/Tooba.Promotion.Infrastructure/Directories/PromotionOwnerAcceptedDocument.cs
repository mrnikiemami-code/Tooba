using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

// Only the actual owner-captured external material is signed. Merchandise terms,
// price proofs, gift choices and the winner are independently reconstructed from S13.
internal sealed record PromotionOwnerCandidateCapture(CampaignCompositionCandidateId Id, long CommercialRevision,
    string TermsFingerprint, string PayloadHash, bool InvariantClaimsComplete,
    IReadOnlyList<CampaignCompositionExclusiveSlice> InvariantClaims, IReadOnlyList<string> RequiredGates,
    IReadOnlyList<CampaignGateEvidence> GateEvidence, CampaignCompositionSelectionOrder? SelectionOrder);

internal sealed record PromotionOwnerGiftCapture(CampaignCompositionCandidateId Id, long CommercialRevision,
    string TermsFingerprint, string PayloadHash, int SalesChannel, bool GrantBindingsComplete,
    IReadOnlyList<CampaignSelectedGiftGrantBinding> GrantBindings);

internal sealed record PromotionOwnerAcceptedDocument(string Purpose, string RequestFingerprint, string ApprovalReference,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, DateTimeOffset CapturedAt, string PartitionVersion,
    string PaidMaterialFingerprint, CampaignCompositionAuthorityFacts Authority,
    CampaignCompositionCapacitySnapshot Capacity, CampaignAcceptedOwnerEvidence Owner,
    IReadOnlyList<PromotionOwnerCandidateCapture> Candidates, IReadOnlyList<PromotionOwnerGiftCapture> Gifts,
    CampaignSelectedShippingOwnerEvidence Shipping, IReadOnlyList<CampaignSelectedDeferredOwnerEvidence> Deferred,
    IReadOnlyList<CampaignSelectedFundingOwnerEvidence> Funding, CampaignSelectedCapacityOwnerEvidence CapacityOwner,
    CampaignLegacyShadowCapture? LegacyShadow);

internal sealed record CampaignAcceptedOwnerAssembly(PromotionOwnerAcceptedDocument Capture,
    CampaignCompositionPolicySnapshot Policy, PromotionFinancialSubjectDocument Subject);
