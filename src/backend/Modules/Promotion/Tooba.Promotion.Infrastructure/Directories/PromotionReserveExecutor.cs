using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Persistence;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Internal reserve execution seam, not the missing owner capability or a public service.
// Only an authenticated owner use case may supply the server-owned scope, subject,
// approved policy and fresh-plan producer. No IPromotionClaimsV2 registration yet.
internal sealed class PromotionReserveExecutor(DbContextOptions<PromotionDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext storeCommerce,
    ICurrentAuthenticatedUser user, IClock clock, IIntegrationEventSerializer events, IPromotionClaimAuthorizer authorizer,
    ILogger<PromotionReserveExecutor> logger)
{
    private const int MaxAttempts = 3;

    internal async Task<PromotionReserveWriteResult> ReserveAsync(CampaignPolicyScope scope,
        CampaignPlanSubject subject, ReservePromotionClaimRequest input, CampaignCompositionPolicySnapshot policy,
        Func<PromotionDbContext, ReservePromotionClaimRequest, CampaignRewardWorkBudget, CancellationToken,
            Task<CampaignAcceptedPlanReceipt?>> revalidate, CampaignRewardWorkBudget budget, CancellationToken token) =>
        ReserveAsync(scope, subject, input, async (db, request, work, ct) =>
        {
            if (policy is null || revalidate is null || !CampaignCompositionSelectionPolicy.AllowsEconomicExecution(policy.Rules)) return null;
            var receipt = await revalidate(db, request, work, ct);
            return receipt is null ? null : new PromotionReservePreparedPlan(policy, receipt);
        }, budget, token);

    internal async Task<PromotionReserveWriteResult> ReserveAsync(CampaignPolicyScope scope,
        CampaignPlanSubject subject, ReservePromotionClaimRequest input,
        Func<PromotionDbContext, ReservePromotionClaimRequest, CampaignRewardWorkBudget, CancellationToken,
            Task<PromotionReservePreparedPlan?>> prepare, CampaignRewardWorkBudget budget, CancellationToken token,
        PromotionAcceptedReserveIdentity? expected = null)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var result = await ReserveCoreAsync(scope, subject, input, prepare, budget, token, expected);
        PromotionClaimTelemetry.Operation("reserve", PromotionClaimTelemetry.Outcome(result.ErrorCode), start);
        return result;
    }

    private async Task<PromotionReserveWriteResult> ReserveCoreAsync(CampaignPolicyScope scope,
        CampaignPlanSubject subject, ReservePromotionClaimRequest input,
        Func<PromotionDbContext, ReservePromotionClaimRequest, CampaignRewardWorkBudget, CancellationToken,
            Task<PromotionReservePreparedPlan?>> prepare, CampaignRewardWorkBudget budget, CancellationToken token,
        PromotionAcceptedReserveIdentity? expected)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current;
        var store = storeCommerce.Current;
        // The Order submit path uses an ambient TransactionScope. An independent receipt/claim
        // transaction must never auto-enlist in it (including read-only replay/recovery).
        bool Current() => System.Transactions.Transaction.Current is null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, storeCommerce.Current)
            && CampaignEconomicScopeAuthority.Matches(scope, context, store)
            && subject is { ActorUserId: Guid actor, GuestBinding: null } && actor != Guid.Empty
            && user.IsAuthenticated && user.UserId == actor;
        if (!Current() || budget is null || authorizer is null)
            return Unavailable();

        // Freeze once before authorization or any I/O; every attempt uses the exact same
        // operation/claim/cart/checkout/intent/choices, never a mutable caller list.
        ReservePromotionClaimRequest request;
        try
        {
            var max = (int)Math.Min(int.MaxValue, Math.Min(budget.RemainingWork, budget.RemainingSnapshotBytes / 256));
            if (max <= 0) return Unavailable();
            request = PromotionCheckoutV2Validation.FreezeReserve(input, max);
            budget.ChargeWork(request.Selections.Gifts.Count);
            budget.ChargePayload(256L * request.Selections.Gifts.Count);
        }
        catch (ContractOperationException ex) when (ex.Code == PromotionErrorCodes.CheckoutV2Invalid)
        {
            return new(ErrorCode: PromotionErrorCodes.CheckoutV2Invalid);
        }
        catch (CampaignCompositionBudgetExceededException) { PromotionClaimTelemetry.Technical("reserve", "resource_limit"); return Unavailable(); }

        if (request.GuestSecret is not null || request.Selections.ProtectedCouponReference is not null)
            return Unavailable(); // no guest/coupon capability has been admitted for economic reserve

        string? principal = null;
        async Task<PromotionClaimAuthorization?> AuthorizeAsync()
        {
            token.ThrowIfCancellationRequested();
            if (!Current()) return null;
            // This is the real owner port, not inferred from a checkout ID, actor header,
            // developer fixture, or mere Order ownership. Renew on EVERY attempt/read.
            var proof = await authorizer.RequireReserveAsync(request, token);
            if (!Current() || proof is null || expected is not null && !MatchesExpected(proof.ReserveBinding, expected)
                || string.IsNullOrWhiteSpace(proof.ServicePrincipalReference)
                || principal is not null && !string.Equals(principal, proof.ServicePrincipalReference, StringComparison.Ordinal))
                return null;
            return proof;
        }

        // Reuse the owning module's configured options/interceptors, not a design-time
        // factory or a new connection string configuration. Each invocation of this
        // function constructs a distinct DbContext and verifies its tenant DB routing.
        bool CorrectDatabase(PromotionDbContext db) => Current() && db.Database.IsNpgsql()
            && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database),
                StringComparison.Ordinal);

        async Task<PromotionReserveWriteResult> AttemptAsync(PromotionClaimAuthorization proof)
        {
            PromotionReserveWriteResult? result = null;
            try
            {
                await using var db = new PromotionDbContext(options);
                if (!CorrectDatabase(db)) return Unavailable();
                var writer = new PromotionReserveWriter(db, commerce, storeCommerce, user, clock, events);
                result = await writer.ReserveAsync(scope, proof, subject, request,
                    ct => prepare is null || !Current()
                        ? Task.FromResult<PromotionReservePreparedPlan?>(null)
                        : prepare(db, request, budget, ct),
                    budget, token);
                return result;
            }
            catch (Exception ex) when (result is not null)
            {
                // Disposal failure must not replace a known committed result or convert
                // an unknown commit to a deterministic rejection. No SQL/credentials/IDs in logs.
                logger.LogWarning("Promotion reserve context disposal failed: {FailureType}", ex.GetType().Name);
                return result!;
            }
        }

        async Task<PromotionReserveWriteResult> RecoverUnknownAsync()
        {
            var unknown = new PromotionReserveWriteResult(ErrorCode: PromotionErrorCodes.CheckoutV2UnknownOutcome);
            PromotionReserveWriteResult? recovered = null;
            try
            {
                // Cancellation after commit cannot turn a possibly durable reservation
                // into failure. If recovery is cancelled, retain UnknownOutcome instead.
                if (token.IsCancellationRequested) return unknown;
                var proof = await AuthorizeAsync();
                if (proof is null) return unknown;
                await using var db = new PromotionDbContext(options);
                if (!CorrectDatabase(db)) return unknown;
                var receipts = new PromotionReserveReceiptStore(db, commerce, storeCommerce, user, clock);
                var key = receipts.Bind(scope, proof, subject, request, budget, token);
                if (key is null) return unknown;
                var stored = await receipts.LookupPrimaryAsync(key, token);
                if (!Current() || stored.Disposition != ReserveReceiptDisposition.Replay
                    || stored.Stored is not { } row || PromotionReserveReceiptStore.Decode(key, row) is not { } receipt)
                    return unknown;
                recovered = new(receipt, receipt.RejectionCode);
                return recovered;
            }
            catch (Exception ex)
            {
                // Unknown is not a definite failure. No new command or operation ID.
                // The exception type is diagnostic only; no SQL, identifiers or secrets.
                logger.LogWarning("Promotion reserve receipt recovery incomplete: {FailureType}", ex.GetType().Name);
                return recovered is not null && Current() ? recovered : unknown;
            }
        }

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            token.ThrowIfCancellationRequested();
            PromotionReserveWriteResult result;
            try
            {
                var proof = await AuthorizeAsync();
                if (proof is null) return Unavailable();
                principal ??= proof.ServicePrincipalReference;
                result = await AttemptAsync(proof);
            }
            catch (CampaignCompositionBudgetExceededException) { return Unavailable(); }
            catch (ContractOperationException) { return Unavailable(); }
            catch (SemanticException) { return Unavailable(); }

            if (result.ErrorCode == PromotionErrorCodes.CheckoutV2UnknownOutcome)
            {
                var recovered = await RecoverUnknownAsync(); // one primary read, never write/reprice
                return Current() ? recovered : new(ErrorCode: PromotionErrorCodes.CheckoutV2UnknownOutcome);
            }
            if (!Current())
                return result.Receipt?.Claim is not null
                    ? new(ErrorCode: PromotionErrorCodes.CheckoutV2UnknownOutcome) : Unavailable();
            if (result.Receipt is not null || result.ErrorCode != PromotionErrorCodes.CheckoutV2Retryable
                || attempt == MaxAttempts)
                return result;

            // Only a known aborted PostgreSQL transaction reaches this branch.
            // Its context has been disposed; there is no transaction/lock during backoff.
            var delay = TimeSpan.FromMilliseconds((20 << (attempt - 1)) + Random.Shared.Next(0, 21));
            await Task.Delay(delay, token);
        }
        return Unavailable();
    }

    private static bool MatchesExpected(PromotionReserveAuthorizationBinding? binding, PromotionAcceptedReserveIdentity expected) =>
        binding is not null && binding.PolicyFingerprint == expected.PolicyFingerprint && binding.PlanId == expected.PlanId
        && binding.Generation == expected.Generation && binding.Currency == expected.Currency && binding.CurrencyScale == expected.CurrencyScale
        && binding.AcceptedFrom == expected.AcceptedFrom && binding.AcceptedUntil == expected.AcceptedUntil
        && binding.AcceptanceReference == expected.AcceptanceReference;

    private static PromotionReserveWriteResult Unavailable() =>
        new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
}
