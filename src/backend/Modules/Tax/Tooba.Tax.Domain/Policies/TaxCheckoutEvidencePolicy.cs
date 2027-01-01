using System.Security.Cryptography;
using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Tax.Contracts.Dtos;
using Tooba.Tax.Contracts.Ports;
using Tooba.Tax.Domain.Aggregates;
using static Tooba.Tax.Domain.Policies.TaxPaidLineEvidencePolicy;

namespace Tooba.Tax.Domain.Policies;

/// <summary>Tax-owner D02 calculation and historical conservation. This pure boundary
/// never creates a policy approval, classifies a foreign row, or grants payment/refund authority.</summary>
public static class TaxCheckoutEvidencePolicy
{
    /// <summary>Version of this explicit net-goods, group and component calculation shape.</summary>
    public const string CalculationVersion = "tooba.tax.checkout-evidence.v1";
    /// <summary>Technical bounded materialization size, not a commercial quantity cap.</summary>
    public const int MaximumSlices = 4096;

    /// <summary>Validate, copy and canonicalize the complete original owner vector before I/O.</summary>
    public static TaxCheckoutEvidenceRequest? FreezeRequest(TaxCheckoutEvidenceRequest? request)
    {
        if (request is null || !ValidRequest(request, true)) return null;
        return request with { Slices = Array.AsReadOnly(Order(request.Slices).ToArray()) };
    }

    private static IEnumerable<TaxCheckoutBasisSlice> Order(IEnumerable<TaxCheckoutBasisSlice> rows) =>
        rows.OrderBy(x => x.Kind).ThenBy(x => x.SubjectId).ThenBy(x => x.OfferId);

    private static bool ValidRequest(TaxCheckoutEvidenceRequest? r, bool currentPrecision)
    {
        if (r is null || !r.Complete || r.CheckoutId == Guid.Empty || r.StoreId == Guid.Empty
            || r.CartId == Guid.Empty || r.CartVersion <= 0 || !Fingerprint(r.AcceptedPlanFingerprint)
            || !Fingerprint(r.AcceptedPayableFingerprint) || !Text(r.Jurisdiction) || r.Jurisdiction.Length > 64
            || !Text(r.Market) || r.Market.Length > 16 || r.Currency is not { Length: 3 }
            || !r.Currency.All(c => c is >= 'A' and <= 'Z') || r.CurrencyScale is not (0 or 2)
            || currentPrecision && FinancialRounder.MoneyPlaces(r.Currency) != r.CurrencyScale || !Utc(r.At)
            || !Utc(r.AcceptedUntil) || r.AcceptedUntil <= r.At
            || r.FundingPresence is not (TaxCheckoutFundingPresence.None or TaxCheckoutFundingPresence.ThirdParty)
            || r.Slices is not { Count: > 0 and <= MaximumSlices }) return false;
        var keys = new HashSet<(TaxCheckoutSliceKind, Guid, Guid?)>();
        var uniqueSubjects = new HashSet<(TaxCheckoutSliceKind, Guid)>();
        var giftRows = new Dictionary<Guid, (Guid Commitment, Guid Supplier, long OriginalCost, long Allocated, int Count, int AllocatedCount)>();
        var giftCommitments = new Dictionary<Guid, Guid>();
        bool hasPaid = false;
        try
        {
            foreach (var s in r.Slices)
            {
                if (s is null || s.SubjectId == Guid.Empty || s.SellerPartyId == Guid.Empty || !Text(s.SourceReference)
                    || s.OriginalMinor < 0 || s.DiscountMinor < 0 || s.DiscountMinor > s.OriginalMinor
                    || s.NetMinor != s.OriginalMinor - s.DiscountMinor || !keys.Add((s.Kind, s.SubjectId, s.OfferId))) return false;
                bool noGift = s.GiftCommitmentId is null && s.ComponentVariantId is null && s.GiftQuantityScaled is null
                    && s.GiftQuantityScale is null && s.GiftRowCostMinor is null && s.GiftComponentCostMinor is null
                    && s.GiftCostAllocationReference is null;
                switch (s.Kind)
                {
                    case TaxCheckoutSliceKind.PaidLine:
                        if (!Id(s.OfferId) || !Id(s.PriceId) || !noGift || !uniqueSubjects.Add((s.Kind, s.SubjectId))) return false;
                        hasPaid = true;
                        break;
                    case TaxCheckoutSliceKind.ShipmentGroup:
                        if (s.OfferId is not null || s.PriceId is not null || !noGift
                            || !uniqueSubjects.Add((s.Kind, s.SubjectId))) return false;
                        break;
                    case TaxCheckoutSliceKind.GiftComponent:
                        if (!Id(s.OfferId) || s.PriceId is not null || !Id(s.GiftCommitmentId)
                            || !Id(s.ComponentVariantId) || s.GiftQuantityScaled is not > 0
                            || s.GiftQuantityScale is not (>= 0 and <= 6) || s.OriginalMinor != 0
                            || s.GiftRowCostMinor is not >= 0 || s.GiftComponentCostMinor is < 0
                            || (s.GiftComponentCostMinor.HasValue ? !Text(s.GiftCostAllocationReference) : s.GiftCostAllocationReference is not null))
                            return false;
                        var commitment = s.GiftCommitmentId!.Value;
                        var originalCost = s.GiftRowCostMinor.GetValueOrDefault();
                        if (giftCommitments.TryGetValue(commitment, out var originalRow) && originalRow != s.SubjectId) return false;
                        giftCommitments[commitment] = s.SubjectId;
                        if (!giftRows.TryGetValue(s.SubjectId, out var previous))
                            previous = (commitment, s.SellerPartyId, originalCost, 0, 0, 0);
                        if (previous.Commitment != commitment || previous.Supplier != s.SellerPartyId || previous.OriginalCost != originalCost)
                            return false;
                        giftRows[s.SubjectId] = (commitment, s.SellerPartyId, originalCost,
                            checked(previous.Allocated + s.GiftComponentCostMinor.GetValueOrDefault()), previous.Count + 1,
                            previous.AllocatedCount + (s.GiftComponentCostMinor.HasValue ? 1 : 0));
                        break;
                    default: return false;
                }
            }
            return hasPaid && giftRows.Values.All(g => g.AllocatedCount == 0
                || g.AllocatedCount == g.Count && g.Allocated == g.OriginalCost);
        }
        catch (OverflowException) { return false; }
    }

    private static bool Id(Guid? id) => id is Guid value && value != Guid.Empty;

    /// <summary>Only one effective deployment-owned policy version may apply to
    /// the exact partition. A conflicting, absent or non-current policy denies.</summary>
    public static TaxCheckoutPolicySnapshot? SelectPolicy(IReadOnlyList<TaxCheckoutPolicySnapshot> policies,
        TaxEvidenceScope scope, TaxCheckoutEvidenceRequest source, DateTimeOffset now)
    {
        if (policies is null || policies.Count > 64 || !ValidRequest(source, true)
            || !ValidScope(scope) || now < source.At || now >= source.AcceptedUntil) return null;
        TaxCheckoutPolicySnapshot? match = null;
        var versions = new HashSet<(Guid PolicyId, long Version, TaxEvidenceScope Scope, Guid StoreId)>();
        foreach (var p in policies)
        {
            if (p is null || p.Scope is null || !versions.Add((p.PolicyId, p.Version, p.Scope, p.StoreId))) return null;
            if (p.Scope != scope || p.StoreId != source.StoreId || p.Jurisdiction != source.Jurisdiction
                || p.Market != source.Market || p.Currency != source.Currency || p.CurrencyScale != source.CurrencyScale
                || source.At < p.ValidFrom || source.At >= p.ValidUntil) continue;
            if (match is not null) return null;
            match = p;
        }
        return match is not null && now < match.ValidUntil && MatchesPolicy(match, scope, source) ? match : null;
    }

    /// <summary>Match one explicit policy to the actual scoped source. No defaults
    /// or policy selected by a caller. Unknown modes never mean zero tax.</summary>
    public static bool MatchesPolicy(TaxCheckoutPolicySnapshot? p, TaxEvidenceScope scope, TaxCheckoutEvidenceRequest r)
    {
        if (p is null || !ValidScope(scope) || p.Scope != scope || p.PolicyId == Guid.Empty || p.Version <= 0
            || !Text(p.ApprovalReference) || p.StoreId != r.StoreId || p.Jurisdiction != r.Jurisdiction
            || p.Market != r.Market || p.Currency != r.Currency || p.CurrencyScale != r.CurrencyScale
            || p.RoundingMode is not QuantityRoundingMode rounding || !Enum.IsDefined(rounding)
            || !Utc(p.ApprovedAt) || !Utc(p.ValidFrom) || !Utc(p.ValidUntil)
            || p.ApprovedAt > p.ValidFrom || p.ValidFrom > r.At || r.At >= p.ValidUntil || r.AcceptedUntil > p.ValidUntil
            || p.Funding is not (TaxCheckoutFundingTreatment.Deny or TaxCheckoutFundingTreatment.NetAfterAllDiscounts)
            || p.Shipping is not (TaxCheckoutShipmentTreatment.Deny or TaxCheckoutShipmentTreatment.NetCharge)
            || (p.Shipping == TaxCheckoutShipmentTreatment.NetCharge ? !Id(p.ShippingCategoryId) : p.ShippingCategoryId is not null)
            || p.Gifts is not (TaxCheckoutGiftTreatment.Deny or TaxCheckoutGiftTreatment.ZeroConsideration or TaxCheckoutGiftTreatment.AllocatedEconomicCost)
            || p.HistoricalAdjustment is not (TaxHistoricalAdjustmentMode.Deny or TaxHistoricalAdjustmentMode.FullOnly or TaxHistoricalAdjustmentMode.CumulativeProportional)
            || (p.HistoricalAdjustment == TaxHistoricalAdjustmentMode.CumulativeProportional
                ? p.HistoricalRoundingMode is not QuantityRoundingMode historical || !Enum.IsDefined(historical)
                : p.HistoricalRoundingMode.HasValue)) return false;
        return true;
    }

    /// <summary>Evaluate the explicitly approved applicable basis, not a new promotion or legal tax assumption.</summary>
    public static long? TaxableBasis(TaxCheckoutPolicySnapshot p, TaxCheckoutFundingPresence funding, TaxCheckoutBasisSlice slice)
    {
        if (funding == TaxCheckoutFundingPresence.Unknown || funding == TaxCheckoutFundingPresence.ThirdParty
            && p.Funding != TaxCheckoutFundingTreatment.NetAfterAllDiscounts) return null;
        return slice.Kind switch
        {
            TaxCheckoutSliceKind.PaidLine => slice.NetMinor,
            TaxCheckoutSliceKind.ShipmentGroup when p.Shipping == TaxCheckoutShipmentTreatment.NetCharge => slice.NetMinor,
            TaxCheckoutSliceKind.GiftComponent when p.Gifts == TaxCheckoutGiftTreatment.ZeroConsideration => 0L,
            TaxCheckoutSliceKind.GiftComponent when p.Gifts == TaxCheckoutGiftTreatment.AllocatedEconomicCost => slice.GiftComponentCostMinor,
            _ => null
        };
    }

    /// <summary>Freeze the exact actual result from the Tax owner's primary classification and rule selection.</summary>
    public static TaxCheckoutSliceEvidence? CaptureSlice(TaxCheckoutEvidenceRequest r, TaxEvidenceScope scope,
        TaxCheckoutPolicySnapshot policy, TaxCheckoutBasisSlice slice, Guid actualCategory, TaxRule rule, TaxCalculationResult result)
    {
        if (result is null || !MatchesPolicy(policy, scope, r) || TaxableBasis(policy, r.FundingPresence, slice) is not long basis
            || policy.RoundingMode is not QuantityRoundingMode rounding || actualCategory == Guid.Empty
            || slice.Kind == TaxCheckoutSliceKind.ShipmentGroup && actualCategory != policy.ShippingCategoryId
            || FreezeRule(rule) is not { } frozen || !ValidRule(frozen, r.Jurisdiction, r.Market, r.At)
            || frozen.CategoryId != actualCategory || result.Outcome != frozen.Outcome || result.CategoryId != actualCategory
            || result.RuleId != frozen.RuleId || result.TaxRate != frozen.ConfiguredRate
            || result.Currency != r.Currency || result.CalculatedAt != r.At) return null;
        try
        {
            if (!TryMinor(result.TaxExclusiveAmount, r.CurrencyScale, out var calculatedBasis) || calculatedBasis != basis
                || !TryMinor(result.TaxAmount, r.CurrencyScale, out var tax)
                || !TryMinor(result.TaxInclusiveAmount, r.CurrencyScale, out var inclusive)
                || !ValidAmounts(basis, r.CurrencyScale, rounding, frozen, tax, inclusive)) return null;
            return new(slice, basis, frozen, RuleHash(scope, frozen), tax, inclusive);
        }
        catch (OverflowException) { return null; }
    }

    /// <summary>Only a complete ordered owner result is evidence. No partial success.</summary>
    public static TaxCheckoutEvidence? CaptureCheckout(TaxCheckoutEvidenceRequest request, TaxEvidenceScope scope,
        TaxCheckoutPolicySnapshot policy, IReadOnlyList<TaxCheckoutSliceEvidence> slices)
    {
        var source = FreezeRequest(request);
        if (source is null || !MatchesPolicy(policy, scope, source) || slices is null || slices.Count != source.Slices.Count) return null;
        var frozen = Array.AsReadOnly(slices.ToArray());
        try
        {
            var result = new TaxCheckoutEvidence(1, CalculationVersion, scope, source, policy, PolicyHash(policy),
                frozen, frozen.Where(x => x.Source.Kind != TaxCheckoutSliceKind.GiftComponent).Sum(x => x.TaxMinor),
                frozen.Where(x => x.Source.Kind == TaxCheckoutSliceKind.GiftComponent).Sum(x => x.TaxMinor), "");
            if (!Complete(result)) return null;
            return result with { EvidenceFingerprint = EvidenceHash(result) };
        }
        catch (Exception ex) when (ex is OverflowException or NullReferenceException) { return null; }
    }

    /// <summary>Verify original evidence against its independently persisted fingerprint.
    /// Never use current policy configuration, category, rule, clock or rate for historical money.</summary>
    public static bool VerifyFrozen(TaxCheckoutEvidence? evidence, string? expectedFingerprint)
    {
        if (evidence is not { SchemaVersion: 1 } || evidence.CalculationVersion != CalculationVersion
            || !Fingerprint(expectedFingerprint) || evidence.EvidenceFingerprint != expectedFingerprint) return false;
        try { return Complete(evidence) && evidence.EvidenceFingerprint == EvidenceHash(evidence); }
        catch (OverflowException) { return false; }
    }

    private static bool Complete(TaxCheckoutEvidence e)
    {
        if (!ValidRequest(e.Source, false) || !MatchesPolicy(e.Policy, e.Scope, e.Source)
            || e.PolicyFingerprint != PolicyHash(e.Policy) || e.Slices is null || e.Slices.Count != e.Source.Slices.Count
            || !e.Source.Slices.SequenceEqual(Order(e.Source.Slices))) return false;
        long customer = 0, gift = 0;
        for (int i = 0; i < e.Slices.Count; i++)
        {
            var s = e.Slices[i];
            if (s is null || s.Source != e.Source.Slices[i] || TaxableBasis(e.Policy, e.Source.FundingPresence, s.Source) != s.TaxableBasisMinor
                || !ValidRule(s.Rule, e.Source.Jurisdiction, e.Source.Market, e.Source.At)
                || !Fingerprint(s.RuleFingerprint) || s.RuleFingerprint != RuleHash(e.Scope, s.Rule)
                || s.Source.Kind == TaxCheckoutSliceKind.ShipmentGroup && s.Rule.CategoryId != e.Policy.ShippingCategoryId
                || !ValidAmounts(s.TaxableBasisMinor, e.Source.CurrencyScale, e.Policy.RoundingMode!.Value, s.Rule, s.TaxMinor, s.InclusiveMinor))
                return false;
            if (s.Source.Kind == TaxCheckoutSliceKind.GiftComponent) gift = checked(gift + s.TaxMinor);
            else customer = checked(customer + s.TaxMinor);
        }
        return customer == e.CustomerTaxMinor && gift == e.GiftEconomicTaxMinor;
    }

    /// <summary>Allocate one historical adjustment only if the frozen owner policy
    /// explicitly permits it. Prior effects must match the original cumulative target;
    /// no current-rate recomputation and no new grant or money mutation.</summary>
    public static TaxHistoricalAdjustmentResult? Adjust(TaxHistoricalAdjustmentRequest? request)
    {
        if (request is null || request.OccurrenceId == Guid.Empty || request.SubjectId == Guid.Empty
            || request.PreviousBasisMinor < 0 || request.PreviousTaxMinor < 0 || request.ProposedBasisMinor <= 0
            || !VerifyFrozen(request.Original, request.ExpectedFingerprint)) return null;
        var e = request.Original;
        var matches = e.Slices.Where(x => x.Source.Kind == request.Kind && x.Source.SubjectId == request.SubjectId
            && x.Source.OfferId == request.OfferId).Take(2).ToArray();
        if (matches.Length != 1) return null;
        var s = matches[0];
        if (request.PreviousBasisMinor > s.TaxableBasisMinor
            || request.ProposedBasisMinor > s.TaxableBasisMinor - request.PreviousBasisMinor) return null;
        long cumulative = checked(request.PreviousBasisMinor + request.ProposedBasisMinor);
        long previousTarget, target;
        if (e.Policy.HistoricalAdjustment == TaxHistoricalAdjustmentMode.FullOnly)
        {
            if (request.PreviousBasisMinor != 0 || request.PreviousTaxMinor != 0 || cumulative != s.TaxableBasisMinor) return null;
            previousTarget = 0; target = s.TaxMinor;
        }
        else if (e.Policy.HistoricalAdjustment == TaxHistoricalAdjustmentMode.CumulativeProportional
            && e.Policy.HistoricalRoundingMode is QuantityRoundingMode mode)
        {
            previousTarget = CumulativeTax(s.TaxableBasisMinor, s.TaxMinor, request.PreviousBasisMinor, mode);
            target = CumulativeTax(s.TaxableBasisMinor, s.TaxMinor, cumulative, mode);
            if (request.PreviousTaxMinor != previousTarget) return null;
        }
        else return null;
        if (target < previousTarget || target > s.TaxMinor) return null;
        return new(request.OccurrenceId, e.EvidenceFingerprint, request.Kind, request.SubjectId, request.OfferId,
            request.ProposedBasisMinor, target - previousTarget, cumulative, target, request.Kind != TaxCheckoutSliceKind.GiftComponent);
    }

    // Exact nonnegative integer rational, avoiding decimal overflow and a second
    // rounding of individually returned units. The full basis consumes the exact original tax.
    private static long CumulativeTax(long originalBasis, long originalTax, long basis, QuantityRoundingMode mode)
    {
        if (basis == 0) return 0;
        if (basis == originalBasis) return originalTax;
        Int128 numerator = (Int128)originalTax * basis;
        Int128 quotient = numerator / originalBasis, remainder = numerator % originalBasis;
        bool roundUp = mode switch
        {
            QuantityRoundingMode.Floor => false,
            QuantityRoundingMode.Ceiling => remainder > 0,
            QuantityRoundingMode.Nearest => 2 * remainder >= originalBasis,
            _ => throw new InvalidOperationException("tax.adjustment.rounding")
        };
        return checked((long)(quotient + (roundUp ? 1 : 0)));
    }

    private static string PolicyHash(TaxCheckoutPolicySnapshot p) =>
        Hash(new { Purpose = "tooba.tax.checkout-policy.v1", Policy = p });
    private static string EvidenceHash(TaxCheckoutEvidence e) => Hash(new
    {
        Purpose = "tooba.tax.checkout-evidence.v1", e.SchemaVersion, e.CalculationVersion, e.Scope, e.Source,
        e.PolicyFingerprint, Slices = e.Slices.Select(x => new { x.Source, x.TaxableBasisMinor, x.RuleFingerprint, x.TaxMinor, x.InclusiveMinor }),
        e.CustomerTaxMinor, e.GiftEconomicTaxMinor
    });
    private static string Hash(object value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value))).ToLowerInvariant();
}
