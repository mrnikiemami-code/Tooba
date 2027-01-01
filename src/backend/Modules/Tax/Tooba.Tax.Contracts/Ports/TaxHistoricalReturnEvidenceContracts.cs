using Tooba.BuildingBlocks;

namespace Tooba.Tax.Contracts.Ports;

/// <summary>Owner-to-owner lookup of exact original Tax evidence for one independently authorized H2 seller.
/// The custodian is Order (original immutable checkout); these IDs alone do not authorize disclosure.</summary>
public sealed record TaxHistoricalReturnEvidenceLookup(Guid CheckoutId, Guid SellerOrderId, Guid SellerPartyId,
    string AcceptedSnapshotFingerprint);

/// <summary>Seller-scoped original Tax row, not a current rate or a refund instruction.</summary>
public sealed record TaxHistoricalReturnProofRow(TaxCheckoutSliceKind Kind, Guid SubjectId, Guid? OfferId,
    Guid RuleId, string RuleFingerprint, string Outcome, long TaxableBasisMinor, long TaxMinor);

/// <summary>Exact original Tax-owner projection from an independently verified complete frozen checkout.
/// The projection exposes only the authorized seller, and distinguishes full-only, cumulative and denied adjustment.</summary>
public sealed record TaxHistoricalReturnEvidence(TaxHistoricalReturnEvidenceLookup Binding, TaxEvidenceScope Scope,
    Guid StoreId, Guid CartId, int CartVersion, string PayableFingerprint, DateTimeOffset AcceptedAt,
    string Market, string Currency, int CurrencyScale, string OriginalEvidenceFingerprint,
    Guid PolicyId, long PolicyVersion, string PolicyFingerprint, TaxHistoricalAdjustmentMode Adjustment,
    QuantityRoundingMode? Rounding, IReadOnlyList<TaxHistoricalReturnProofRow> Rows);

/// <summary>Original checkout custodian read; implementation in the authoritative Order owner must independently
/// verify the complete H2, exact current caller/seller scope, stored original Tax payload and independent digest.
/// No partial fallback, current policy read, or cross-seller payload is allowed.</summary>
public interface ITaxHistoricalReturnEvidenceReader
{
    /// <summary>Return the exact verified seller projection, null when any owner fact is absent.</summary>
    Task<TaxHistoricalReturnEvidence?> ReadAsync(TaxHistoricalReturnEvidenceLookup lookup, CancellationToken cancellationToken);
}

/// <summary>Pure Tax-owner projection from already independently authorized original H2 and frozen Tax material.
/// The caller must obtain the original digest from the custodian, not from the supplied evidence itself.</summary>
public interface ITaxHistoricalReturnEvidenceProjector
{
    /// <summary>Validates complete frozen evidence; issues only the requested seller rows. No monetary effect.</summary>
    TaxHistoricalReturnEvidence? Project(TaxHistoricalReturnEvidenceLookup binding, TaxCheckoutEvidence original,
        string expectedIndependentFingerprint);
}
