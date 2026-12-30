using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>بررسی داخلی سبد بدون انتخاب برنده و بدون نوشتن در دفتر مصرف.</summary>
public sealed record EvaluateCheckoutQuery(CheckoutAssessmentRequest Input) : IRequest<Result<CheckoutAssessment>>
{
    /// <inheritdoc />
    public override string ToString() => nameof(EvaluateCheckoutQuery);
}

/// <summary>احراز از مسیر مشترک سبد و تقلیل پاسخ به وضعیت قابل‌انتقال.</summary>
public sealed class EvaluateCheckoutQueryHandler(ICampaignFullRewardBatchReader reader, ICurrentAuthenticatedUser user)
    : IRequestHandler<EvaluateCheckoutQuery, Result<CheckoutAssessment>>
{
    /// <inheritdoc />
    public Task<Result<CheckoutAssessment>> Handle(EvaluateCheckoutQuery request, CancellationToken token) =>
        PromotionOperation.ExecuteAsync<CheckoutAssessment>(async () =>
        {
            token.ThrowIfCancellationRequested();
            var input = request.Input;
            var authenticated = user.IsAuthenticated;
            var buyer = user.UserId;
            if (input is null || input.CartId == Guid.Empty || input.ExpectedCartVersion <= 0
                || input.GuestSecret is { Length: > 256 } || !PromotionCheckoutV2Validation.ValidPayment(input.Payment)
                || input.ShippingSelectionRevision is <= 0 || input.ProtectedCouponReference == Guid.Empty)
                throw InvalidRequest();
            if (authenticated != buyer.HasValue || buyer == Guid.Empty
                || (!authenticated && string.IsNullOrWhiteSpace(input.GuestSecret)))
                throw Unavailable();

            var payment = input.Payment is { } choice
                ? new CampaignSelectedPaymentMethod(input.CartId, input.ExpectedCartVersion, choice.Currency, choice.MethodId)
                : null;
            var batch = await reader.ReadCompleteAsync(input.CartId, input.ExpectedCartVersion, buyer,
                input.GuestSecret, payment, input.GiftSelections, token,
                input.ShippingSelectionRevision, input.ProtectedCouponReference);
            token.ThrowIfCancellationRequested();
            if (authenticated != user.IsAuthenticated || buyer != user.UserId || batch.Eligibility.CartId != input.CartId)
                throw Unavailable();
            var status = AssessPrepared(input, batch, buyer, token);
            return new CheckoutAssessment(status, status == CheckoutAssessmentStatus.ChoiceRequired ? batch.ChoiceRequirements : null);
        });

    private static ContractOperationException InvalidRequest() =>
        new(PromotionErrorCodes.CheckoutV2Invalid);

    private static ContractOperationException Unavailable() =>
        new(PromotionErrorCodes.CheckoutV2Unavailable);

    // The full reader must supply the new projection; an older/targeted reader
    // cannot silently fall back to a decision list. This is coverage, not admission.
    private static bool ProjectionMatches(CampaignRewardBatchPreparation batch,
        CampaignCompositionEvidence evidence, CancellationToken token)
    {
        if (batch.CompositionProjection is not { } projection
            || projection.CartId != batch.Eligibility.CartId || projection.CartVersion != batch.Eligibility.CartVersion
            || projection.EvaluatedAt != batch.Eligibility.EvaluatedAt
            || projection.Partitions.Count != evidence.Currencies.Count) return false;
        var currencies = evidence.Currencies.ToHashSet(StringComparer.Ordinal);
        var keys = new Dictionary<(string Currency, Guid Revision), (CampaignCompositionCandidateSeed? Seed, int? Scale)>();
        foreach (var partition in projection.Partitions)
        {
            token.ThrowIfCancellationRequested();
            if (!currencies.Remove(partition.Currency) || partition.CurrencyScale is < 0 or > 4) return false;
            foreach (var seed in partition.Candidates)
            {
                token.ThrowIfCancellationRequested();
                if (partition.CurrencyScale is null || seed.Header.Currency != partition.Currency
                    || seed.Id.CampaignId != seed.Header.CampaignId || seed.Id.RevisionId != seed.Header.RevisionId
                    || !keys.TryAdd((partition.Currency, seed.Id.RevisionId), (seed, partition.CurrencyScale))) return false;
            }
            foreach (var revision in partition.NegativeRevisionIds)
            {
                token.ThrowIfCancellationRequested();
                if (!keys.TryAdd((partition.Currency, revision), (null, partition.CurrencyScale))) return false;
            }
        }
        if (currencies.Count != 0 || keys.Count != batch.Candidates.Count) return false;
        foreach (var candidate in batch.Candidates)
        {
            token.ThrowIfCancellationRequested();
            var d = candidate.Eligibility;
            if (!keys.Remove((d.Currency, d.RevisionId), out var row) || d.Eligible is null) return false;
            if (d.Eligible == false)
            {
                if (row.Seed is not null) return false;
            }
            else if (row.Seed is not { } seed || candidate.Terms is not { } terms
                || row.Scale != terms.CurrencyScale || seed.Id.CampaignId != d.CampaignId
                || seed.Header.TermsFingerprint != d.TermsFingerprint || seed.PayloadHash != candidate.PayloadHash
                || seed.Header.RevisionNumber != d.CampaignRevision) return false;
        }
        return keys.Count == 0;
    }

    /// <summary>Check the final-fenced complete owner batch; positive status is diagnostic only.</summary>
    public static CheckoutAssessmentStatus AssessPrepared(CheckoutAssessmentRequest input,
        CampaignRewardBatchPreparation batch, Guid? buyer, CancellationToken token)
    {
        if (batch.Eligibility.CartVersion != input.ExpectedCartVersion)
            return CheckoutAssessmentStatus.RepriceRequired;
        if (batch.RequestStatus == "EVALUATION_RESOURCE_LIMIT")
            return CheckoutAssessmentStatus.ResourceLimit;
        var decisions = batch.Eligibility.Decisions;
        if (batch.RequestStatus is not null || batch.GiftChoiceRequestStatus is not null
            || batch.Composition is not { Complete: true, Selections: { } selections } composition
            || batch.ChoiceRequirements is null || decisions.Count != batch.Candidates.Count
            || !ProjectionMatches(batch, composition, token)
            || selections.ShippingGroups is null || selections.CartId != input.CartId
            || selections.CartVersion != input.ExpectedCartVersion || selections.ShippingSelectionRevision != input.ShippingSelectionRevision
            || (input.ShippingSelectionRevision.HasValue ? selections.ShippingGroups.Count == 0 : selections.ShippingGroups.Count != 0)
            || selections.Payment != (input.Payment is { } payment
                ? new CampaignSelectedPaymentMethod(input.CartId, input.ExpectedCartVersion, payment.Currency, payment.MethodId) : null)
            || input.Payment is { } method && !composition.Currencies.Contains(method.Currency))
            return CheckoutAssessmentStatus.IncompleteFacts;

        var binding = batch.VerifiedCoupon;
        bool targeted = input.ProtectedCouponReference.HasValue;
        if (targeted)
        {
            // A targeted batch cannot stand in for a complete automatic batch or
            // expose a choice without the same exact subject and durable reference.
            if (binding is null || binding.TokenId == Guid.Empty || binding.Scope is not { IsValid: true }
                || binding.Reference != input.ProtectedCouponReference
                || binding.CartId != input.CartId || binding.CartVersion != input.ExpectedCartVersion
                || buyer is null || input.GuestSecret is not null
                || binding.Subject is not { ActorUserId: Guid actor, CustomerId: Guid customer, GuestBinding: null }
                || actor != buyer || customer == Guid.Empty || binding.Scope != batch.CompositionProjection!.Scope
                || binding.ValidFrom > batch.Eligibility.EvaluatedAt || binding.ValidUntil <= batch.Eligibility.EvaluatedAt
                || decisions.Count != 1 || decisions[0].Eligible != true
                || decisions[0].CampaignId != binding.CampaignId || decisions[0].RevisionId != binding.RevisionId)
                return CheckoutAssessmentStatus.IncompleteFacts;
        }
        else if (binding is not null) return CheckoutAssessmentStatus.IncompleteFacts;

        // The full S13 batch maps each verified decision in order. A targeted or
        // truncated projection cannot establish that no campaign is eligible.
        var seen = new HashSet<(string Currency, Guid RevisionId)>();
        var positive = false;
        for (var i = 0; i < decisions.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var candidate = batch.Candidates[i];
            var decision = decisions[i];
            if (decision != candidate.Eligibility || decision.Eligible is null || decision.CampaignId == Guid.Empty
                || decision.RevisionId == Guid.Empty || decision.CampaignRevision <= 0
                || decision.Currency is not { Length: 3 } || decision.Currency.Any(c => c is < 'A' or > 'Z')
                || !seen.Add((decision.Currency, decision.RevisionId)))
                return CheckoutAssessmentStatus.IncompleteFacts;
            if (decision.Eligible == false)
            {
                if (candidate.Status != "NOT_ELIGIBLE") return CheckoutAssessmentStatus.IncompleteFacts;
                continue;
            }
            if (candidate.Terms is null || candidate.PayloadHash is null || candidate.Facts is null
                || candidate.Facts.UnresolvedGates.Count != 0
                || (targeted ? !candidate.Terms.HasCoupon || candidate.Terms.Document.Limits?.ClaimPolicy != "code"
                    : candidate.Terms.HasCoupon || candidate.Terms.Document.Limits?.ClaimPolicy == "code"))
                return CheckoutAssessmentStatus.IncompleteFacts;
            positive = true;
        }
        // Explicit owner choices were verified independently of rule stamps. Never
        // return choice identities for a foreign cart or a negative/unknown batch.
        if (batch.ChoiceRequirements.Count > 0)
            return positive && batch.ChoiceRequirements.All(c => c.CartId == input.CartId
                && c.CartVersion == input.ExpectedCartVersion && composition.Currencies.Contains(c.Currency)
                && c.Options.Count is >= 1 and <= 20
                && (!targeted || c.Currency == decisions[0].Currency && c.Options.All(o => o.Selection.CampaignId == binding!.CampaignId
                    && o.Selection.RevisionId == binding.RevisionId
                    && o.Selection.TermsFingerprint == decisions[0].TermsFingerprint)))
                ? CheckoutAssessmentStatus.ChoiceRequired : CheckoutAssessmentStatus.IncompleteFacts;
        if (!positive) return CheckoutAssessmentStatus.NoEligible;
        // ChoiceRequired remains a safe identity-only diagnostic. A positive batch
        // without a whole-partition merchandise basis cannot establish a final evaluation.
        foreach (var partition in batch.CompositionProjection!.Partitions)
        {
            token.ThrowIfCancellationRequested();
            if (partition.Candidates.Count == 0) continue;
            if (partition.MerchandisePreparation is not { Status: CampaignSelectedMerchandiseStatus.Prepared, Basis: { } basis }
                || basis.CartId != batch.Eligibility.CartId || basis.CartVersion != batch.Eligibility.CartVersion
                || basis.EvaluatedAt != batch.Eligibility.EvaluatedAt || basis.Scope != batch.CompositionProjection.Scope
                || basis.Money.Currency.Code != partition.Currency || basis.Money.Currency.Scale != partition.CurrencyScale)
                return CheckoutAssessmentStatus.IncompleteFacts;
        }
        return CheckoutAssessmentStatus.PolicyBlocked;
    }
}
