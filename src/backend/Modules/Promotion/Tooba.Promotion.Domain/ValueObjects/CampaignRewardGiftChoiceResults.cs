namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Exact selection of a previously displayed row and its effective immutable owner
/// commitment. For a bundle the composition fingerprint binds the displayed exact revision.
/// Caller data proves neither stock, supplier admission nor economics.</summary>
public sealed record CampaignRewardGiftChoiceSelection(Guid RowId, Guid EffectiveCommitmentId,
    string? CompositionFingerprint = null);

/// <summary>Internal S13 selection target. An empty list requests available options; exactly
/// one row is allowed. S15 owns transport/cart-version and public DTO validation.</summary>
public sealed record CampaignRewardGiftChoiceRequest(Guid CampaignId, Guid RevisionId, string TermsFingerprint,
    Guid BenefitId, IReadOnlyList<CampaignRewardGiftChoiceSelection> Selections);

/// <summary>Only verified currently feasible options. No valuation, funding shares, payable,
/// component availability quantities or reservation of unchosen options.</summary>
public sealed record CampaignRewardGiftChoiceOption(CampaignRewardGiftChoiceSelection Selection,
    Guid OriginalCommitmentId, string RowKind, Guid? OfferId, Guid? BundleId, long? BundleRevision,
    Guid SupplierPartyId, Guid? AgreementId, string? AgreementFingerprint)
{
    /// <summary>Gets the single-unit quantity of a choice option.</summary>
    public decimal Quantity => 1m;
}

/// <summary>Status of a gift-choice evaluation.</summary>
public enum CampaignRewardGiftChoiceStatus
{
    /// <summary>One of the displayed options must be selected.</summary>
    ChoiceRequired,
    /// <summary>The selected gift row was verified.</summary>
    Selected,
    /// <summary>The selection request is invalid or targets a foreign row.</summary>
    InvalidChoice,
    /// <summary>The requested gift is unavailable under current supply facts.</summary>
    GiftUnavailable,
    /// <summary>The choice context could not be proven.</summary>
    Blocked
}

/// <summary>ChoiceRequired has only option identities; Selected is an internal diagnostic
/// for exactly one gift row. Other statuses have neither options nor financial results.</summary>
public sealed record CampaignRewardGiftChoiceProposal(Guid CampaignId, Guid RevisionId, string TermsFingerprint,
    Guid BenefitId, string Currency, int CurrencyScale, IReadOnlyList<Guid> MatchedLineIds,
    CampaignRewardGiftChoiceStatus Status, string Reason, IReadOnlyList<CampaignRewardGiftChoiceOption> Options,
    CampaignRewardGiftCalculation? Calculation, IReadOnlyList<string> ExecutionGates)
{
    /// <summary>Gets a value indicating that S14 composition is required.</summary>
    public bool RequiresComposition => true;
}
