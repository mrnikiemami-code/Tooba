using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Storefront;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Bridges only independently verified Order lifecycle facts. No registered fallback
/// owner exists. The reader's fact determines all command identities before hashing.</summary>
internal sealed class PromotionTerminalOwnerAuthority(IEnumerable<IOrderPromotionTerminalAuthorityReader> owners,
    ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores, ICurrentAuthenticatedUser user, IClock clock)
{
    internal bool HasSingleProvider => owners.Take(2).Count() == 1;

    internal sealed record Verified(CampaignPolicyScope Scope, CampaignPlanSubject Subject, PromotionTerminalCommand Command,
        PromotionClaimAuthorization Proof, DateTimeOffset ExpiresAt);

    internal async Task<Verified?> ReadAsync(OrderPromotionTerminalLookup lookup, PromotionTerminalCommand? expected,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current; var store = stores.Current; var actor = user.UserId;
        var authenticated = user.IsAuthenticated;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null && store is not null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && user.UserId == actor && user.IsAuthenticated == authenticated
            && (authenticated ? actor is Guid id && id != Guid.Empty : actor is null);
        if (lookup is null || lookup.OperationId == Guid.Empty || lookup.CheckoutId == Guid.Empty
            || lookup.ClaimId == Guid.Empty || lookup.IntentId == Guid.Empty || lookup.CartId == Guid.Empty
            || budget is null || !Current()) return null;
        var providers = owners.Take(2).ToArray();
        if (providers.Length != 1) return null;
        var fact = await providers[0].ReadAsync(lookup, token);
        if (!Current() || fact is null || fact.Scope is not { } s
            || fact.OperationId != lookup.OperationId || fact.CheckoutId != lookup.CheckoutId
            || lookup.ClaimId.HasValue && fact.ClaimId != lookup.ClaimId
            || lookup.IntentId.HasValue && fact.IntentId != lookup.IntentId
            || lookup.CartId.HasValue && fact.CartId != lookup.CartId
            || fact.ClaimId == Guid.Empty || fact.IntentId == Guid.Empty || fact.CartId == Guid.Empty
            || fact.ActorUserId == Guid.Empty || fact.CustomerId == Guid.Empty || authenticated && fact.ActorUserId != actor
            || fact.ExpectedClaimVersion != 1 || !Utc(fact.ValidFrom) || !Utc(fact.ValidUntil) || !Utc(fact.ClaimExpiresAt)
            || !Reference(fact.LifecycleReference) || fact.ExpiryBarrierReference is not null && !Reference(fact.ExpiryBarrierReference)
            || s.Edition != context!.Edition.Edition.ToString()) return null;
        var scope = new CampaignPolicyScope(s.DeploymentId, context.Edition.Edition, s.TenantId, s.StoreId, s.Market);
        if (!CampaignEconomicScopeAuthority.Matches(scope, context, store)) return null;
        var subject = new CampaignPlanSubject(fact.ActorUserId, fact.CustomerId, null);
        var reason = fact.Reason switch
        {
            OrderPromotionTerminalReason.Unspecified => PromotionClaimReleaseReason.Unspecified,
            OrderPromotionTerminalReason.CheckoutCancelled => PromotionClaimReleaseReason.CheckoutCancelled,
            OrderPromotionTerminalReason.OrderRejected => PromotionClaimReleaseReason.OrderRejected,
            OrderPromotionTerminalReason.Compensation => PromotionClaimReleaseReason.Compensation,
            _ => (PromotionClaimReleaseReason)(-1)
        };
        var operation = fact.Operation switch
        {
            OrderPromotionTerminalOperation.Commit => PromotionClaimOperation.Commit,
            OrderPromotionTerminalOperation.Release => PromotionClaimOperation.Release,
            OrderPromotionTerminalOperation.Expire => PromotionClaimOperation.Expire,
            _ => (PromotionClaimOperation)0
        };
        var command = new PromotionTerminalCommand(operation, fact.OperationId, fact.ClaimId, fact.CheckoutId,
            fact.IntentId, fact.ExpectedClaimVersion, fact.OrderId, fact.OrderEventId, reason);
        if (expected is not null && expected != command) return null;
        var principal = OrderPromotionClaimAuthorizer.Principal;
        string intent;
        switch (operation)
        {
            case PromotionClaimOperation.Commit when reason == PromotionClaimReleaseReason.Unspecified
                && fact.OrderId is Guid order && order != Guid.Empty && fact.OrderEventId is Guid evt && evt != Guid.Empty:
                intent = CampaignClaimIntentHash.Commit(scope, principal, subject,
                    new(command.OperationId, command.ClaimId, command.CheckoutId, command.ExpectedVersion, command.OrderIntentId, order, evt), budget, token);
                break;
            case PromotionClaimOperation.Release when reason is (PromotionClaimReleaseReason.CheckoutCancelled
                or PromotionClaimReleaseReason.OrderRejected or PromotionClaimReleaseReason.Compensation)
                && fact.OrderId != Guid.Empty && fact.OrderEventId is Guid cancellation && cancellation != Guid.Empty
                && (reason != PromotionClaimReleaseReason.Compensation || fact.OrderId.HasValue):
                intent = CampaignClaimIntentHash.Release(scope, principal, subject,
                    new(command.OperationId, command.ClaimId, command.CheckoutId, command.ExpectedVersion, command.OrderIntentId,
                        command.OrderId, cancellation, reason), budget, token);
                break;
            case PromotionClaimOperation.Expire when reason == PromotionClaimReleaseReason.Unspecified
                && fact.OrderId is null && fact.OrderEventId is null && fact.ExpiryBarrierReference is not null:
                if (CampaignClaimIntentHash.ExpireOperationId(scope, command.ClaimId, command.ExpectedVersion, budget, token) != command.OperationId)
                    return null;
                intent = CampaignClaimIntentHash.Expire(scope, principal, subject, command.CheckoutId, command.OrderIntentId,
                    command.ClaimId, command.ExpectedVersion, budget, token);
                break;
            default: return null;
        }
        var observed = clock.UtcNow.ToUniversalTime();
        var now = new DateTimeOffset(observed.UtcTicks - observed.UtcTicks % 10, TimeSpan.Zero);
        if (now < fact.ValidFrom || now >= fact.ValidUntil || !Current()) return null;
        // Technical lease is renewed by the independent owner, not by extending its proof.
        var until = now.AddSeconds(30);
        if (fact.ValidUntil < until) until = fact.ValidUntil;
        var proof = new PromotionClaimAuthorization(operation, context, scope.StoreId, fact.OperationId,
            fact.CheckoutId, fact.ClaimId, fact.CartId, fact.IntentId, fact.OrderId, fact.OrderEventId, fact.ActorUserId,
            principal, fact.LifecycleReference, now, until,
            TerminalBinding: new(fact.CustomerId, intent, fact.ExpectedClaimVersion, reason, fact.LifecycleReference,
                fact.ExpiryBarrierReference, fact.ReplayOnly, fact.ClaimExpiresAt));
        return Current() ? new(scope, subject, command, proof, fact.ClaimExpiresAt) : null;
    }

    private static bool Utc(DateTimeOffset t) => t.Offset == TimeSpan.Zero && t.UtcTicks % 10 == 0;
    private static bool Reference(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 512;
}
