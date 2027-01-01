using Tooba.Tax.Contracts.Ports;
using Tooba.Tax.Domain.Policies;

namespace Tooba.Tax.Infrastructure.Adapters;

/// <summary>Tax-owner seller projection of the original validated evidence, without current configuration or rates.</summary>
internal sealed class TaxHistoricalReturnEvidenceProjector : ITaxHistoricalReturnEvidenceProjector
{
    public TaxHistoricalReturnEvidence? Project(TaxHistoricalReturnEvidenceLookup binding, TaxCheckoutEvidence original,
        string expectedIndependentFingerprint)
    {
        if (binding is null || binding.CheckoutId == Guid.Empty || binding.SellerOrderId == Guid.Empty ||
            binding.SellerPartyId == Guid.Empty || string.IsNullOrWhiteSpace(binding.AcceptedSnapshotFingerprint) ||
            !TaxCheckoutEvidencePolicy.VerifyFrozen(original, expectedIndependentFingerprint) ||
            binding.CheckoutId != original.Source.CheckoutId) return null;
        var rows = original.Slices.Where(x => x.Source.SellerPartyId == binding.SellerPartyId)
            .OrderBy(x => x.Source.Kind).ThenBy(x => x.Source.SubjectId).ThenBy(x => x.Source.OfferId)
            .Select(x => new TaxHistoricalReturnProofRow(x.Source.Kind, x.Source.SubjectId, x.Source.OfferId,
                x.Rule.RuleId, x.RuleFingerprint, x.Rule.Outcome.ToString(), x.TaxableBasisMinor, x.TaxMinor)).ToArray();
        if (rows.Length == 0) return null;
        return new(binding, original.Scope, original.Source.StoreId, original.Source.CartId, original.Source.CartVersion,
            original.Source.AcceptedPayableFingerprint, original.Source.At, original.Source.Market,
            original.Source.Currency, original.Source.CurrencyScale, original.EvidenceFingerprint,
            original.Policy.PolicyId, original.Policy.Version, original.PolicyFingerprint,
            original.Policy.HistoricalAdjustment, original.Policy.HistoricalRoundingMode, rows);
    }
}
