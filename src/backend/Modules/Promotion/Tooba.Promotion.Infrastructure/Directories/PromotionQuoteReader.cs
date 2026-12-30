using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Persistence;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// All collaborators here are read boundaries. No reserve executor, claim writer,
// order acceptance, payment, cache write, or owner-signing service is injected.
internal sealed class PromotionQuoteReader(DbContextOptions<PromotionDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, IClock clock, CampaignRewardEvaluationSettings settings,
    CampaignRewardBatchReader rewards, PromotionOwnerApprovalProjection approvals,
    PromotionOwnerPolicyCatalog policies, PromotionFinancialSubjectAuthority subjects,
    CampaignAuthenticatedCartFence cartFence, ILogger<PromotionQuoteReader> logger) : IPromotionQuoteReader
{
    public Task<PromotionQuoteOutcome> QuoteAsync(CheckoutAssessmentRequest input, CancellationToken token) =>
        QuoteCoreAsync(input, null, null, token);

    public async Task<PromotionQuoteReadResult> QuoteWithShadowAsync(CheckoutAssessmentRequest input, CancellationToken token)
    {
        var shadow = CampaignPromotionShadowPolicy.Unavailable(PromotionShadowReason.MissingVerifiedFacts);
        CampaignSimulatorEconomics? economics = null;
        var outcome = await QuoteCoreAsync(input, value => shadow = value, value => economics = value, token);
        return new(outcome, outcome.Status == PromotionQuoteStatus.ResourceLimit
            ? CampaignPromotionShadowPolicy.Unavailable(PromotionShadowReason.ResourceLimit) : shadow,
            outcome.Status == PromotionQuoteStatus.Quoted ? economics : null);
    }

    private async Task<PromotionQuoteOutcome> QuoteCoreAsync(CheckoutAssessmentRequest input,
        Action<PromotionShadowAssessment>? observeShadow, Action<CampaignSimulatorEconomics>? observeEconomics, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var budget = new CampaignRewardWorkBudget(settings);
        try
        {
            var max = (int)Math.Min(int.MaxValue, Math.Min(budget.RemainingWork, budget.RemainingSnapshotBytes / 256));
            if (max <= 0) return PromotionQuoteOutcome.Limited();
            var request = PromotionCheckoutV2Validation.FreezeQuote(input, max);
            budget.ChargeWork(request.GiftSelections!.Count);
            budget.ChargePayload(256L * request.GiftSelections.Count);
            var context = commerce.Current; var store = stores.Current;
            var scope = CampaignEconomicScopeAuthority.Resolve(context, store);
            if (scope is null || store is null || request.GuestSecret is not null
                || user.UserId is not Guid actor || actor == Guid.Empty || !user.IsAuthenticated
                || !Enum.TryParse<SalesChannel>(store.SalesChannel, true, out var channel)
                || !Enum.IsDefined(channel) || !string.Equals(channel.ToString(), store.SalesChannel?.Trim(), StringComparison.OrdinalIgnoreCase))
                return PromotionQuoteOutcome.Incomplete();

            await using var db = new PromotionDbContext(options);
            bool Current() => System.Transactions.Transaction.Current is null && user.IsAuthenticated && user.UserId == actor
                && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
                && CampaignEconomicScopeAuthority.Matches(scope, context, store)
                && db.Database.CurrentTransaction is null && !db.ChangeTracker.Entries().Any();
            if (!Current() || !db.Database.IsNpgsql() || !string.Equals(db.Database.GetConnectionString(),
                ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal)) return PromotionQuoteOutcome.Incomplete();

            var key = PromotionOwnerQuoteCapture.Fingerprint(scope, actor, (int)channel, request, budget, token);
            var capture = await approvals.ReadAsync<PromotionOwnerQuoteDocument>(key, "quote-facts", budget, token);
            if (!Current()) return PromotionQuoteOutcome.Incomplete();

            // Exactly one complete, final-fenced S13 pass. Even when an external
            // quote approval is absent, its safe identity-only choice can be shown.
            var payment = request.Payment is { } selected
                ? new CampaignSelectedPaymentMethod(request.CartId, request.ExpectedCartVersion, selected.Currency, selected.MethodId) : null;
            var batch = await rewards.ReadQuoteCompleteAsync(request.CartId, request.ExpectedCartVersion, actor, payment,
                request.GiftSelections, request.ShippingSelectionRevision, request.ProtectedCouponReference, budget, token);
            if (!Current() || batch.Eligibility.CartId != request.CartId) return PromotionQuoteOutcome.Incomplete();
            budget.ChargeWork((long)batch.Candidates.Count + batch.Eligibility.Decisions.Count);
            var diagnostic = EvaluateCheckoutQueryHandler.AssessPrepared(request, batch, actor, token);
            if (diagnostic == CheckoutAssessmentStatus.RepriceRequired) return PromotionQuoteOutcome.Reprice();
            if (diagnostic == CheckoutAssessmentStatus.ResourceLimit) return PromotionQuoteOutcome.Limited();
            if (diagnostic == CheckoutAssessmentStatus.IncompleteFacts) return PromotionQuoteOutcome.Incomplete();
            if (batch.CompositionProjection is not { Scope: not null } projection || projection.Scope != scope
                || projection.CartId != request.CartId || projection.CartVersion != request.ExpectedCartVersion
                || projection.Partitions.Count != 1) return PromotionQuoteOutcome.Incomplete();
            if (diagnostic == CheckoutAssessmentStatus.ChoiceRequired)
                return PromotionQuoteOutcome.ChoiceRequired(batch.ChoiceRequirements!);

            // The H0 result represents exactly one currency. Never report a partial/mixed-cart proposal.
            if (!PromotionOwnerQuoteCapture.Matches(capture, scope, actor, (int)channel, request, key, clock.UtcNow))
                return PromotionQuoteOutcome.Incomplete();
            var owner = capture!.Owner;
            var partition = projection.Partitions[0];
            if (partition.MerchandisePreparation is not { Status: CampaignSelectedMerchandiseStatus.Prepared, Basis: not null }
                || partition.Currency != capture.Selection.Authority.Currency.Code
                || partition.CurrencyScale != capture.Selection.Authority.Currency.Scale)
                return PromotionQuoteOutcome.Incomplete();

            var version = CampaignAcceptedPlanFactsReader.CaptureVersion(batch, projection, partition, budget, token);
            if (version is null || version != owner.PartitionVersion) return PromotionQuoteOutcome.Reprice();
            var policy = await policies.ReadCurrentAsync(scope, budget, token);
            if (!Current() || policy is null || policy.Identity != owner.Window.Policy) return PromotionQuoteOutcome.Blocked();
            var subject = await subjects.ReadAsync(scope, actor, budget, token);
            if (!Current() || subject is null || !PromotionOwnerQuoteCapture.SubjectMatches(owner, subject, budget))
                return PromotionQuoteOutcome.Incomplete();
            var facts = CampaignOwnerSelectionBinder.Bind(capture.Selection, policy, subject, projection,
                partition, batch, version, budget, token);
            if (facts is null || !Current()) return PromotionQuoteOutcome.Incomplete();

            // Local primary re-read verifies generation, revocations, every publication,
            // capacity balance and initialization proof in the same snapshot (no locks/reserve).
            if (!await CampaignAcceptedLocalFactsFence.VerifyAsync(db, commerce, stores, clock, owner.Window, facts,
                owner.Publications, owner.Proofs, budget, token) || !Current())
                return PromotionQuoteOutcome.Incomplete();
            var calculated = CampaignAcceptedPlanPolicy.EvaluateProposal(facts.Candidates, facts.Authority, facts.Capacity,
                facts.Policy, facts.Evidence, owner, budget, token);
            if (calculated.Status == CampaignCompositionStatus.ResourceLimit) return PromotionQuoteOutcome.Limited();
            if (calculated.Status == CampaignCompositionStatus.PolicyBlocked) return PromotionQuoteOutcome.Blocked();
            if (calculated.Status is not (CampaignCompositionStatus.Evaluated or CampaignCompositionStatus.NoEligible)
                || calculated.ProposalId is null || calculated.MaterialFingerprint is null) return PromotionQuoteOutcome.Incomplete();

            // The cart must still be owned, active, unchanged and cover this exact
            // signed validity window at the end of the read. Do not extend the window.
            var cart = await cartFence.ReadAsync(scope, store.SalesChannel, actor, request.CartId, request.ExpectedCartVersion, budget, token);
            var now = clock.UtcNow;
            if (!Current() || cart is null || !CampaignAuthenticatedCartFence.Covers(cart, owner.Window.ValidFrom, owner.Window.ValidUntil)
                || !PromotionOwnerQuoteCapture.Matches(capture, scope, actor, (int)channel, request, key, now)
                || !policy.IsCurrent(policy.Identity, scope, now)) return PromotionQuoteOutcome.Reprice();
            var identity = new PromotionQuoteIdentity(request.CartId, request.ExpectedCartVersion, partition.Currency,
                capture.Selection.Authority.Currency.Scale, policy.Identity.Version, policy.Identity.Fingerprint,
                owner.Window.Generation, calculated.ProposalId, calculated.MaterialFingerprint,
                owner.Window.ValidFrom, owner.Window.ValidUntil, request.ShippingSelectionRevision, request.Payment?.MethodId);
            if (calculated.Status == CampaignCompositionStatus.NoEligible) return PromotionQuoteOutcome.NoEligible(identity);
            var proposal = calculated.Selection is { } result
                ? CampaignQuoteProjection.Project(identity, result, facts.Evidence, budget, token) : null;
            if (proposal is null) return PromotionQuoteOutcome.Incomplete();
            // Diagnostic only, on the exact selected receipt and a separately purpose-bound
            // captured legacy result from the same read. Never re-evaluate or alter the quote.
            if (observeShadow is not null)
                observeShadow(CampaignPromotionShadowPolicy.CompareProposal(capture.LegacyShadow, calculated,
                    facts.Evidence, owner, budget, token));
            if (observeEconomics is not null)
                observeEconomics(CampaignSimulatorProjection.Project(identity.Currency, identity.CurrencyScale,
                    proposal.MerchandiseOriginalMinor, proposal.MerchandiseNetMinor, proposal.ShippingOriginalMinor,
                    proposal.ShippingNetMinor, proposal.Lines, proposal.ShippingGroups, proposal.Gifts,
                    proposal.DeferredAwards, facts.Evidence.Basis, budget, token));
            // Projection/shadow work consumes the same bounded invocation. Expiry or
            // a changed commerce/actor during that work cannot emit a usable proposal.
            var completedAt = clock.UtcNow;
            if (!Current() || completedAt < owner.Window.ValidFrom || completedAt >= owner.Window.ValidUntil
                || !policy.IsCurrent(policy.Identity, scope, completedAt)) return PromotionQuoteOutcome.Reprice();
            return PromotionQuoteOutcome.Quoted(proposal);
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return PromotionQuoteOutcome.Limited();
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or NullReferenceException or InvalidOperationException)
        {
            token.ThrowIfCancellationRequested();
            // A signed payload can still be structurally incomplete, and an owner reader
            // can fail. An unproved quote must not expose private material or become money.
            logger.LogWarning("Promotion quote unavailable: {FailureType}", ex.GetType().Name);
            return PromotionQuoteOutcome.Incomplete();
        }
    }
}
