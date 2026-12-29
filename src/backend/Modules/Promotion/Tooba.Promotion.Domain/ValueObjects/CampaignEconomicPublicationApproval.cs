namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Trusted owner output only; not a transport DTO or a proof producer.
/// Both the current commercial revision and exact prospective revision (or unchanged adoption)
/// must have been independently authorized. Opening evidence never seeds a financial balance.</summary>
internal sealed record CampaignEconomicPublicationApproval(CampaignPolicyScope Scope, Guid CampaignId, Guid RevisionId,
    long ExpectedCommercialRevision, long ResultingCommercialRevision, long ExpectedGeneration, Guid ActorId,
    string TermsFingerprint, string PayloadHash, CampaignCompositionPolicySnapshot Policy,
    CampaignPolicyIdentity CurrentApprovedPolicy, CampaignGateReport Gates, string AdmissionReference,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, CampaignCapacityDefinition Definition,
    long DefinitionVersion, string DefinitionProofReference, string? NoPreviousObligationsProofReference);

internal sealed record CampaignEconomicPublicationSeal(string ScopeFingerprint, string DefinitionHash,
    string EvidenceHash, DateTimeOffset ValidUntil);
