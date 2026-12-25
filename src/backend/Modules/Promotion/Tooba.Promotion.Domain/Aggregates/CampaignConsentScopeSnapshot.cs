using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>Write-once authored consent scope for a frozen contract revision; no mutable draft foreign keys.</summary>
public sealed class CampaignConsentScopeSnapshot
{
    private CampaignConsentScopeSnapshot() { }

    /// <summary>Frozen contract revision identity.</summary>
    public Guid RevisionId { get; private set; }

    /// <summary>Exact terms fingerprint verified at confirmation.</summary>
    public string TermsFingerprint { get; private set; } = "";

    /// <summary>Canonical authored scope material snapshot.</summary>
    public string ScopeMaterial { get; private set; } = "";

    /// <summary>Bounded scope and condition metadata JSON without full member sets.</summary>
    public string MetadataJson { get; private set; } = "";

    /// <summary>Creates the frozen header for a contract revision.</summary>
    public static CampaignConsentScopeSnapshot Create(Guid revisionId, string fingerprint,
        string scopeMaterial, string metadataJson)
    {
        if (revisionId == Guid.Empty || string.IsNullOrWhiteSpace(fingerprint) || fingerprint.Length != 64
            || string.IsNullOrWhiteSpace(scopeMaterial) || string.IsNullOrWhiteSpace(metadataJson))
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        return new CampaignConsentScopeSnapshot
        {
            RevisionId = revisionId, TermsFingerprint = fingerprint,
            ScopeMaterial = scopeMaterial, MetadataJson = metadataJson,
        };
    }
}

/// <summary>Immutable copied membership, scoped to the original selection identity and contract revision.</summary>
public sealed class CampaignConsentScopeMember
{
    private CampaignConsentScopeMember() { }

    /// <summary>Frozen contract revision identity.</summary>
    public Guid RevisionId { get; private set; }

    /// <summary>Original authored selection set identity.</summary>
    public Guid SelectionSetId { get; private set; }

    /// <summary>Copied member reference identity.</summary>
    public Guid ReferenceId { get; private set; }

    /// <summary>Creates an immutable copied membership row.</summary>
    public static CampaignConsentScopeMember Create(Guid revisionId, Guid selectionSetId, Guid referenceId)
    {
        if (revisionId == Guid.Empty || selectionSetId == Guid.Empty || referenceId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        return new CampaignConsentScopeMember
        {
            RevisionId = revisionId, SelectionSetId = selectionSetId, ReferenceId = referenceId,
        };
    }
}
