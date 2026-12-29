using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Persistence;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Real calculation and reserve boundary. No producer means no new economic hold,
/// but authentic durable receipts remain recoverable without owner pricing or policy I/O.</summary>
internal sealed class PromotionAcceptedReserveV2Adapter(DbContextOptions<PromotionDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, IClock clock, CampaignRewardEvaluationSettings settings, PromotionReserveExecutor executor,
    IEnumerable<ICampaignAcceptedPlanFactsReader> readers, CampaignAuthenticatedCartFence cartFence)
    : IPromotionAcceptedReserveV2, IPromotionShadowComparisonReader
{
    private static PromotionAcceptedReserveAttempt Unavailable() => new(null, PromotionErrorCodes.CheckoutV2Unavailable);

    public async Task<PromotionVerifiedAcceptedSubject?> VerifyAcceptedAsync(ReservePromotionClaimRequest input,
        PromotionAcceptedReserveIdentity expected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Bind(expected) is not { } context) return null;
        var budget = new CampaignRewardWorkBudget(settings);
        try
        {
            var request = Freeze(input, budget);
            await using var db = new PromotionDbContext(options);
            if (!Current(context) || !db.Database.IsNpgsql() || !string.Equals(db.Database.GetConnectionString(),
                    ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal)) return null;
            var plan = await PrepareAsync(db, request, expected, context, null, budget, token);
            return Current(context) && plan?.Receipt.Header.Subject is { ActorUserId: Guid actor, CustomerId: Guid customer }
                ? new(actor, customer) : null;
        }
        catch (ContractOperationException) { return null; }
        catch (CampaignCompositionBudgetExceededException) { return null; }
        catch (SemanticException) { return null; }
    }

    public async Task<PromotionAcceptedReserveAttempt> ReserveAcceptedAsync(ReservePromotionClaimRequest input,
        PromotionAcceptedReserveIdentity expected, Guid expectedCustomerId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (expectedCustomerId == Guid.Empty || Bind(expected) is not { } context) return Unavailable();
        var budget = new CampaignRewardWorkBudget(settings);
        var subject = new CampaignPlanSubject(context.Actor, expectedCustomerId, null);
        // The executor independently authenticates the exact durable Order row. The delegate
        // is invoked ONLY following a missing receipt and fresh authority, before local locks.
        var result = await executor.ReserveAsync(context.Scope, subject, input,
            (db, request, work, ct) => PrepareAsync(db, request, expected, context, subject, work, ct), budget, token, expected);
        return new(result.Receipt, result.ErrorCode);
    }

    public async Task<Result<PromotionShadowAssessment>> CompareAsync(ComparePromotionShadowRequest input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var assessment = CampaignPromotionShadowPolicy.Unavailable(PromotionShadowReason.MissingVerifiedFacts);
        if (input is null || Bind(input.Expected) is not { } invocation) return Result.Success(assessment);
        var budget = new CampaignRewardWorkBudget(settings);
        try
        {
            var request = Freeze(input.Selection, budget);
            await using var db = new PromotionDbContext(options);
            if (!Current(invocation) || !db.Database.IsNpgsql() || !string.Equals(db.Database.GetConnectionString(),
                    ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal)) return Result.Success(assessment);
            // Exactly the existing read-only accepted-plan preparation. It never enters the
            // reserve executor or writer. The capture comes only from the authenticated producer.
            var prepared = await PrepareAsync(db, request, input.Expected, invocation, null, budget, token,
                (facts, evidence, result) => assessment = result.Receipt is { Revalidated: true } receipt
                    ? CampaignPromotionShadowPolicy.Compare(facts.LegacyShadow, receipt, evidence, facts.Owner, budget, token)
                    : CampaignPromotionShadowPolicy.Unavailable(result.Status == CampaignAcceptedPlanStatus.ResourceLimit
                        ? PromotionShadowReason.ResourceLimit : PromotionShadowReason.MissingVerifiedFacts));
            token.ThrowIfCancellationRequested();
            return Result.Success(Current(invocation) && (prepared is not null || assessment.Status != PromotionShadowStatus.Compared) ? assessment
                : CampaignPromotionShadowPolicy.Unavailable(PromotionShadowReason.MissingVerifiedFacts));
        }
        catch (CampaignCompositionBudgetExceededException)
        { return Result.Success(CampaignPromotionShadowPolicy.Unavailable(PromotionShadowReason.ResourceLimit)); }
        catch (ContractOperationException) { return Result.Success(CampaignPromotionShadowPolicy.Unavailable(PromotionShadowReason.MissingVerifiedFacts)); }
        catch (SemanticException) { return Result.Success(CampaignPromotionShadowPolicy.Unavailable(PromotionShadowReason.MissingVerifiedFacts)); }
    }

    private sealed record Invocation(CommerceContext Commerce, StoreCommerceContext Store, Guid Actor, CampaignPolicyScope Scope);

    private Invocation? Bind(PromotionAcceptedReserveIdentity expected)
    {
        var context = commerce.Current;
        var store = stores.Current;
        if (expected is null || context is null || store is null || user.UserId is not Guid actor || actor == Guid.Empty
            || expected.Edition != context.Edition.Edition.ToString()
            || !CampaignCanonicalWriter.IsFingerprint(expected.PlanId) || !CampaignCanonicalWriter.IsFingerprint(expected.PolicyFingerprint)
            || expected.Generation <= 0 || expected.Currency is not { Length: 3 }
            || !expected.Currency.All(c => c is >= 'A' and <= 'Z') || expected.CurrencyScale is < 0 or > 4
            || expected.AcceptedFrom.Offset != TimeSpan.Zero || expected.AcceptedUntil.Offset != TimeSpan.Zero
            || expected.AcceptedFrom.UtcTicks % 10 != 0 || expected.AcceptedUntil.UtcTicks % 10 != 0
            || expected.AcceptedUntil <= expected.AcceptedFrom
            || expected.AcceptanceReference is not { Length: > 0 and <= 256 } || string.IsNullOrWhiteSpace(expected.AcceptanceReference))
            return null;
        var scope = new CampaignPolicyScope(expected.DeploymentId, context.Edition.Edition, expected.TenantId, expected.StoreId, expected.Market);
        var invocation = new Invocation(context, store, actor, scope);
        return Current(invocation) ? invocation : null;
    }

    private bool Current(Invocation invocation) => System.Transactions.Transaction.Current is null
        && user.IsAuthenticated && user.UserId == invocation.Actor && ReferenceEquals(invocation.Commerce, commerce.Current)
        && ReferenceEquals(invocation.Store, stores.Current)
        && CampaignEconomicScopeAuthority.Matches(invocation.Scope, invocation.Commerce, invocation.Store);

    private static ReservePromotionClaimRequest Freeze(ReservePromotionClaimRequest input, CampaignRewardWorkBudget budget)
    {
        var max = (int)Math.Min(int.MaxValue, Math.Min(budget.RemainingWork, budget.RemainingSnapshotBytes / 256));
        if (max <= 0) throw new CampaignRewardResourceLimitException();
        var request = PromotionCheckoutV2Validation.FreezeReserve(input, max);
        budget.ChargeWork(request.Selections.Gifts.Count);
        budget.ChargePayload(256L * request.Selections.Gifts.Count);
        return request;
    }

    private async Task<PromotionReservePreparedPlan?> PrepareAsync(PromotionDbContext db, ReservePromotionClaimRequest request,
        PromotionAcceptedReserveIdentity expected, Invocation invocation, CampaignPlanSubject? requiredSubject,
        CampaignRewardWorkBudget budget, CancellationToken token,
        Action<CampaignAcceptedPlanFacts, CampaignSelectedCompositionEvidence, CampaignAcceptedPlanResult>? observeShadow = null)
    {
        if (!Current(invocation) || request.GuestSecret is not null || db.Database.CurrentTransaction is not null || db.ChangeTracker.Entries().Any()) return null;
        var sources = readers.Take(2).ToArray();
        if (sources.Length != 1) return null; // no fallback, no arbitrary provider selection
        var facts = await sources[0].ReadAsync(db, request, expected, budget, token);
        if (!Current(invocation) || db.Database.CurrentTransaction is not null || db.ChangeTracker.Entries().Any()
            || facts?.Owner?.Header?.Subject is not { ActorUserId: Guid actor, CustomerId: Guid customer, GuestBinding: null } subject
            || actor != invocation.Actor || customer == Guid.Empty || requiredSubject is not null && requiredSubject != subject
            || facts.Owner.Proofs is null || facts.Owner.Payment is null || facts.Authority is null || facts.Policy is null
            || facts.Evidence is null || facts.Evidence.Gifts is null || facts.Owner.Payment.MethodId != request.Selections.Payment?.MethodId
            || request.Selections.Payment is { } pay && pay.Currency != expected.Currency
            || facts.Authority.ShippingSelectionRevision != request.Selections.ShippingSelectionRevision)
            return null;
        var header = new CampaignPlanHeader(invocation.Scope, subject, request.CartId, request.CartVersion,
            request.CheckoutId, request.OrderIntentId, expected.Currency, expected.CurrencyScale,
            new(request.PolicyVersion, expected.PolicyFingerprint), expected.Generation, expected.AcceptedFrom, expected.AcceptedUntil);
        if (facts.Owner.Header != header || facts.Owner.ProtectedCouponReference != request.Selections.ProtectedCouponReference)
            return null;
        var evidence = facts.Evidence;
        if (request.Selections.ProtectedCouponReference is Guid reference)
        {
            // This is a real locally bound reference, not the caller DTO or a
            // proof invented by an accepted-facts producer. Fresh read before locks.
            var binding = await new PromotionCouponAdmissionStore(db).ReadBindingAsync(header, reference, budget, token);
            if (binding is null || evidence.Sources is not { Count: 1 } || !Current(invocation)
                || evidence.Sources[0].Candidate.Id != new CampaignCompositionCandidateId(binding.CampaignId, binding.RevisionId))
                return null;
            evidence = evidence with { Sources = [evidence.Sources[0] with { Coupon = binding }] };
        }
        budget.ChargeWork(facts.Owner.Proofs.Count);
        // The provider must verify the real checkout reference. Matching strings alone
        // are not authority; the engine below also hashes its full proof/version/window.
        if (!facts.Owner.Proofs.Any(p => p.Kind == CampaignAcceptedProofKind.Checkout
                && p.Key == request.CheckoutId.ToString("N") && p.Reference == expected.AcceptanceReference)
            || !ExactGiftChoices(request, evidence, budget, token)) return null;
        // An independent primary Cart point proof is not a customer, checkout or funding grant.
        // The accepted promise must fit the actual owner's current active lifetime; never shorten it.
        var cartProof = await cartFence.ReadAsync(invocation.Scope, invocation.Store.SalesChannel,
            invocation.Actor, request.CartId, request.CartVersion, budget, token);
        if (cartProof is null || !CampaignAuthenticatedCartFence.Covers(cartProof, expected.AcceptedFrom, expected.AcceptedUntil)
            || !Current(invocation) || db.Database.CurrentTransaction is not null || db.ChangeTracker.Entries().Any()) return null;
        // The external proof producer cannot substitute local epochs, balances or a replica read.
        // One batched primary snapshot for the complete candidate set; no work on receipt-only replay.
        if (!await CampaignAcceptedLocalFactsFence.VerifyAsync(db, commerce, stores, clock, facts, budget, token)
            || !Current(invocation) || db.Database.CurrentTransaction is not null || db.ChangeTracker.Entries().Any()) return null;
        var result = CampaignAcceptedPlanPolicy.Revalidate(header, new(expected.PlanId, request.AcceptedPlanFingerprint),
            facts.Candidates, facts.Authority, facts.Capacity, facts.Policy, evidence, facts.Owner, budget, token);
        if (!Current(invocation)) return null;
        observeShadow?.Invoke(facts, evidence, result);
        return Current(invocation) && result.Receipt is { Revalidated: true } receipt ? new(facts.Policy, receipt) : null;
    }

    private static bool ExactGiftChoices(ReservePromotionClaimRequest request, CampaignSelectedCompositionEvidence evidence,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        budget.ChargeWork((long)request.Selections.Gifts.Count + evidence.Gifts.Count);
        var selected = new Dictionary<(Guid, Guid), CheckoutGiftSelection>();
        foreach (var gift in request.Selections.Gifts)
            if (!selected.TryAdd((gift.RevisionId, gift.BenefitId), gift)) return false;
        foreach (var candidate in evidence.Gifts)
        {
            token.ThrowIfCancellationRequested();
            if (candidate?.Choices is null) return false;
            budget.ChargeWork(candidate.Choices.Count);
            foreach (var (benefit, choice) in candidate.Choices)
            {
                if (choice?.Selections is not { Count: 1 } || !selected.Remove((candidate.Id.RevisionId, benefit), out var exact)
                    || choice.CampaignId != exact.CampaignId || choice.RevisionId != exact.RevisionId
                    || choice.TermsFingerprint != exact.TermsFingerprint || choice.BenefitId != exact.BenefitId
                    || choice.Selections[0] != new CampaignRewardGiftChoiceSelection(exact.RowId, exact.EffectiveCommitmentId,
                        exact.CompositionFingerprint)) return false;
            }
        }
        return selected.Count == 0;
    }
}
