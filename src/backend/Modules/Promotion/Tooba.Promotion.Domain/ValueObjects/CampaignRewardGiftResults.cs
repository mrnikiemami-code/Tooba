namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Immutable gift entitlement provenance and computed cost; never merchandise saving or payable.</summary>
public sealed record CampaignRewardGiftAwardShare(Guid ShareId, Guid AllocationId, int AllocationOrder,
    string PartyType, Guid? PartyId, int ShareBps, long FrozenMinor, long ProposedMinor);

/// <summary>مؤلفه هدیه با هویت عرضه‌کننده، تعداد و سیاست مقدار.</summary>
public sealed record CampaignRewardGiftAwardComponent(Guid OfferId, Guid VariantId, Guid SupplierPartyId,
    decimal UnitsPerGift, decimal ProposedQuantity, CampaignRewardQuantityFact QuantityPolicy);

/// <summary>ردیف پیشنهاد هدیه با تعهد منجمد، هزینه و شواهد تأمین.</summary>
public sealed record CampaignRewardGiftAwardRow(Guid RowId, Guid? TierId, Guid OriginalCommitmentId,
    Guid EffectiveCommitmentId, Guid? SupplierRequestId, Guid? AgreementId, string? AgreementFingerprint,
    int? ProposalVersion, Guid SupplierPartyId, Guid PlanId, string Authority, string RowKind,
    Guid ReferenceOfferId, Guid? BundleId, long? BundleRevision, string? CompositionFingerprint,
    Guid PriceId, decimal FrozenQuantity, decimal ProposedQuantity, long FrozenUnitMinor, long FrozenTotalMinor,
    long ProposedCostMinor, IReadOnlyList<CampaignRewardGiftAwardShare> Shares,
    IReadOnlyList<CampaignRewardGiftAwardComponent> Components)
{
    /// <summary>هزینه قابل پرداخت مشتری برای هدیه صفر است.</summary>
    public long CustomerChargeMinor => 0;
}

/// <summary>Combined demand for one Offer within a single proposed complete intent. No stock reservation.</summary>
public sealed record CampaignRewardGiftDemand(Guid OfferId, Guid VariantId, Guid SupplierPartyId,
    decimal PaidQuantity, decimal GiftQuantity, decimal AvailableQuantity);

/// <summary>محاسبه هدیه برای نسخه دقیق شروط همراه با ردیف‌ها و نیاز موجودی.</summary>
public sealed record CampaignRewardGiftCalculation(Guid RevisionId, string TermsFingerprint,
    string Currency, int CurrencyScale, IReadOnlyList<Guid> MatchedLineIds,
    long? Repetitions, long? CountCap, long ProposedCostMinor,
    IReadOnlyList<CampaignRewardGiftAwardRow> Rows, IReadOnlyList<CampaignRewardGiftDemand> Demand)
{
    /// <summary>هزینه قابل پرداخت مشتری برای هدیه صفر است.</summary>
    public long CustomerChargeMinor => 0;
}

/// <summary>Diagnostic only. A blocked proposal has no partial award; S14 must resolve overlap.</summary>
public sealed record CampaignRewardGiftProposal(Guid BenefitId, CampaignRewardGoodsStatus Status,
    string Reason, CampaignRewardGiftCalculation? Calculation, IReadOnlyList<string> ExecutionGates)
{
    /// <summary>پیشنهاد هدیه نیازمند ترکیب و احراز نهایی است.</summary>
    public bool RequiresComposition => true;
}
