namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Trusted owner output only; not a transport DTO or a proof producer.
/// Both the current commercial revision and exact prospective revision (or unchanged adoption)
/// must have been independently authorized. Opening evidence never seeds a financial balance.</summary>
public sealed record CampaignEconomicPublicationApproval(CampaignPolicyScope Scope, Guid CampaignId, Guid RevisionId,
    long ExpectedCommercialRevision, long ResultingCommercialRevision, long ExpectedGeneration, Guid ActorId,
    string TermsFingerprint, string PayloadHash, CampaignCompositionPolicySnapshot Policy,
    CampaignPolicyIdentity CurrentApprovedPolicy, CampaignGateReport Gates, string AdmissionReference,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, CampaignCapacityDefinition Definition,
    long DefinitionVersion, string DefinitionProofReference, string? NoPreviousObligationsProofReference);

/// <summary>Domain-issued fingerprint of the verified economic publication approval.</summary>
public sealed record CampaignEconomicPublicationSeal
{
    internal CampaignEconomicPublicationSeal(string ScopeFingerprint, string DefinitionHash,
        string EvidenceHash, DateTimeOffset ValidUntil)
    {
        this.ScopeFingerprint = ScopeFingerprint;
        this.DefinitionHash = DefinitionHash;
        this.EvidenceHash = EvidenceHash;
        this.ValidUntil = ValidUntil;
    }

    /// <summary>Domain-calculated scope fingerprint.</summary>
    public string ScopeFingerprint { get; internal init; }

    /// <summary>Domain-calculated definition hash.</summary>
    public string DefinitionHash { get; internal init; }

    /// <summary>Domain-calculated evidence hash.</summary>
    public string EvidenceHash { get; internal init; }

    /// <summary>Domain-calculated valid until.</summary>
    public DateTimeOffset ValidUntil { get; internal init; }
}
