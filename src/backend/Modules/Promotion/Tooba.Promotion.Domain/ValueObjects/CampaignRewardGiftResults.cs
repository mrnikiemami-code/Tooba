namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Immutable gift entitlement provenance and computed cost; never merchandise saving or payable.</summary>
public sealed record CampaignRewardGiftAwardShare(Guid ShareId, Guid AllocationId, int AllocationOrder,
    string PartyType, Guid? PartyId, int ShareBps, long FrozenMinor, long ProposedMinor);

/// <summary>Resolved component demand for one gift award row.</summary>
public sealed record CampaignRewardGiftAwardComponent(Guid OfferId, Guid VariantId, Guid SupplierPartyId,
    decimal UnitsPerGift, decimal ProposedQuantity, CampaignRewardQuantityFact QuantityPolicy);

/// <summary>Frozen immutable gift award row with provenance, cost and shares.</summary>
public sealed record CampaignRewardGiftAwardRow(Guid RowId, Guid? TierId, Guid OriginalCommitmentId,
    Guid EffectiveCommitmentId, Guid? SupplierRequestId, Guid? AgreementId, string? AgreementFingerprint,
    int? ProposalVersion, Guid SupplierPartyId, Guid PlanId, string Authority, string RowKind,
    Guid ReferenceOfferId, Guid? BundleId, long? BundleRevision, string? CompositionFingerprint,
    Guid PriceId, decimal FrozenQuantity, decimal ProposedQuantity, long FrozenUnitMinor, long FrozenTotalMinor,
    long ProposedCostMinor, IReadOnlyList<CampaignRewardGiftAwardShare> Shares,
    IReadOnlyList<CampaignRewardGiftAwardComponent> Components)
{
    /// <summary>Gets the customer charge, which is always zero for a gift award row.</summary>
    public long CustomerChargeMinor => 0;
}

/// <summary>Combined demand for one Offer within a single proposed complete intent. No stock reservation.</summary>
public sealed record CampaignRewardGiftDemand(Guid OfferId, Guid VariantId, Guid SupplierPartyId,
    decimal PaidQuantity, decimal GiftQuantity, decimal AvailableQuantity);

/// <summary>Independent gift calculation with frozen rows and combined owner demand.</summary>
public sealed record CampaignRewardGiftCalculation(Guid RevisionId, string TermsFingerprint,
    string Currency, int CurrencyScale, IReadOnlyList<Guid> MatchedLineIds,
    long? Repetitions, long? CountCap, long ProposedCostMinor,
    IReadOnlyList<CampaignRewardGiftAwardRow> Rows, IReadOnlyList<CampaignRewardGiftDemand> Demand)
{
    /// <summary>Gets the customer charge, which is always zero for gift calculations.</summary>
    public long CustomerChargeMinor => 0;
}

/// <summary>Diagnostic only. A blocked proposal has no partial award; S14 must resolve overlap.</summary>
public sealed record CampaignRewardGiftProposal(Guid BenefitId, CampaignRewardGoodsStatus Status,
    string Reason, CampaignRewardGiftCalculation? Calculation, IReadOnlyList<string> ExecutionGates)
{
    /// <summary>Gets a value indicating that S14 composition is required.</summary>
    public bool RequiresComposition => true;
}
