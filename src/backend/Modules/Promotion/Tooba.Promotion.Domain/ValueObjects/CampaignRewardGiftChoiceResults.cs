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
    /// <summary>تعداد ثابت یک گزینه هدیه در انتخاب.</summary>
    public decimal Quantity => 1m;
}

/// <summary>وضعیت انتخاب هدیه.</summary>
public enum CampaignRewardGiftChoiceStatus
{
    /// <summary>انتخاب معتبر مشتری لازم است.</summary>
    ChoiceRequired,
    /// <summary>یک گزینه معتبر انتخاب شده است.</summary>
    Selected,
    /// <summary>گزینه انتخاب‌شده نامعتبر است.</summary>
    InvalidChoice,
    /// <summary>هدیه در دسترس نیست.</summary>
    GiftUnavailable,
    /// <summary>شواهد یا سیاست لازم مانع ادامه است.</summary>
    Blocked
}

/// <summary>ChoiceRequired has only option identities; Selected is an internal diagnostic
/// for exactly one gift row. Other statuses have neither options nor financial results.</summary>
public sealed record CampaignRewardGiftChoiceProposal(Guid CampaignId, Guid RevisionId, string TermsFingerprint,
    Guid BenefitId, string Currency, int CurrencyScale, IReadOnlyList<Guid> MatchedLineIds,
    CampaignRewardGiftChoiceStatus Status, string Reason, IReadOnlyList<CampaignRewardGiftChoiceOption> Options,
    CampaignRewardGiftCalculation? Calculation, IReadOnlyList<string> ExecutionGates)
{
    /// <summary>پیشنهاد هدیه پیش از ترکیب نهایی است.</summary>
    public bool RequiresComposition => true;
}
