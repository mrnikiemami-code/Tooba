namespace Tooba.Promotion.Domain.ValueObjects;

// Distinct signed pre-acceptance material. A Checkout or OrderIntent identity
// is neither supplied nor manufactured by the quote path.
/// <summary>Server-read proof material for the distinct pre-acceptance quote purpose.</summary>
public sealed record CampaignQuoteOwnerEvidence(bool Complete, CampaignEconomicReadWindow Window,
    CampaignPlanSubject Subject, string RequestFingerprint, string ApprovalReference, string PartitionVersion,
    string InvocationBaselineFingerprint, CampaignAcceptedTtl Ttl, CampaignAcceptedPayment Payment,
    Guid? ProtectedCouponReference, IReadOnlyList<CampaignAcceptedPublication> Publications,
    IReadOnlyList<CampaignPlanConsent> Consents, IReadOnlyList<CampaignAcceptedProof> Proofs,
    IReadOnlyList<CampaignAcceptedReversal> Reversals);

/// <summary>Domain-issued quote calculation; it is not a reservation or accepted plan.</summary>
public sealed record CampaignQuoteCalculation
{
    internal CampaignQuoteCalculation(CampaignCompositionStatus Status,
        string? ProposalId = null, string? MaterialFingerprint = null, CampaignSelectedCompositionEvaluation? Selection = null)
    {
        this.Status = Status;
        this.ProposalId = ProposalId;
        this.MaterialFingerprint = MaterialFingerprint;
        this.Selection = Selection;
    }

    /// <summary>Domain-calculated status.</summary>
    public CampaignCompositionStatus Status { get; internal init; }

    /// <summary>Domain-calculated proposal id.</summary>
    public string? ProposalId { get; internal init; }

    /// <summary>Domain-calculated material fingerprint.</summary>
    public string? MaterialFingerprint { get; internal init; }

    /// <summary>Domain-calculated selection.</summary>
    public CampaignSelectedCompositionEvaluation? Selection { get; internal init; }
}
