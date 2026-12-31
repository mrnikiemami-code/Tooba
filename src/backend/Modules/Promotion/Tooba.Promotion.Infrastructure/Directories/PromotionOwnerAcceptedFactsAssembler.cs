using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Authenticated exact owner capture, independently approved policy and financial
/// subject. No capture means no expensive candidate pass. A signed capture is not a reserve
/// grant: actual S13, local primary publication/capacity and Cart remain independent.</summary>
internal sealed partial class PromotionOwnerAcceptedFactsAssembler(PromotionOwnerApprovalProjection projection,
    PromotionOwnerPolicyCatalog policies, PromotionFinancialSubjectAuthority subjects,
    ICurrentAuthenticatedUser user, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores, IClock clock)
    : ICampaignAcceptedOwnerFactsAssembler
{
    public async Task<CampaignAcceptedOwnerAssembly?> PreflightAsync(CampaignPolicyScope scope, Guid actor,
        ReservePromotionClaimRequest request, PromotionAcceptedReserveIdentity expected,
        CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        var context = commerce.Current; var store = stores.Current;
        bool Current() => System.Transactions.Transaction.Current is null && user.IsAuthenticated && actor != Guid.Empty
            && user.UserId == actor && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        if (!Current() || request.GuestSecret is not null) return null;
        var key = Fingerprint(scope, actor, request, expected, budget, ct);
        var capture = await projection.ReadAsync<PromotionOwnerAcceptedDocument>(key, "accepted-facts", budget, ct);
        if (!Current() || capture is null || !MatchesCapture(capture, scope, actor, request, expected, key, clock.UtcNow))
            return null;
        var policy = await policies.ReadCurrentAsync(scope, budget, ct);
        if (!Current() || policy is null || policy.Identity != new CampaignPolicyIdentity(request.PolicyVersion, expected.PolicyFingerprint))
            return null;
        var subject = await subjects.ReadAsync(scope, actor, budget, ct);
        var now = clock.UtcNow;
        if (!Current() || subject is null || capture.Owner.Header.Subject.CustomerId != subject.CustomerId
            || subject.ValidFrom > expected.AcceptedFrom || subject.ValidUntil < expected.AcceptedUntil
            || !policy.IsCurrent(policy.Identity, scope, now)
            || !MatchesCapture(capture, scope, actor, request, expected, key, now)) return null;
        return new(capture, policy, subject);
    }

    internal static bool MatchesCapture(PromotionOwnerAcceptedDocument? c, CampaignPolicyScope scope, Guid actor,
        ReservePromotionClaimRequest request, PromotionAcceptedReserveIdentity expected, string key, DateTimeOffset at)
    {
        if (c is null || c.Purpose != "accepted-facts" || c.RequestFingerprint != key
            || !CampaignCanonicalWriter.IsFingerprint(key) || !CampaignCanonicalWriter.IsFingerprint(c.PartitionVersion)
            || !CampaignCanonicalWriter.IsFingerprint(c.PaidMaterialFingerprint)
            || !PromotionOwnerApprovalProjection.Window(c.ApprovalReference, c.ValidFrom, c.ValidUntil, at)
            || c.ValidFrom > expected.AcceptedFrom || c.ValidUntil < expected.AcceptedUntil
            || c.CapturedAt.Offset != TimeSpan.Zero || c.CapturedAt.UtcTicks % 10 != 0
            || c.CapturedAt < expected.AcceptedFrom || c.CapturedAt >= expected.AcceptedUntil
            || c.CapturedAt > at || at < expected.AcceptedFrom || at >= expected.AcceptedUntil
            || c.Owner is not { Complete: true, Header: not null, Proofs: not null }
            || c.Owner.Header.Subject is not { ActorUserId: Guid buyer, CustomerId: Guid customer, GuestBinding: null }
            || buyer != actor || customer == Guid.Empty || c.Owner.EvaluatedAt != c.CapturedAt
            || c.Owner.ProtectedCouponReference != request.Selections.ProtectedCouponReference
            || c.Owner.Payment is null || c.Owner.Payment.MethodId != request.Selections.Payment?.MethodId
            || c.Authority is not { Complete: true, Resources: not null } || c.Capacity is not { Complete: true, Entries: not null }
            || c.Authority.Scope != scope || c.Authority.CartId != request.CartId
            || c.Authority.CartVersion != request.CartVersion || c.Authority.EvaluatedAt != c.CapturedAt
            || c.Authority.Currency is not { Code: not null } || c.Authority.Currency.Code != expected.Currency
            || c.Authority.Currency.Scale != expected.CurrencyScale
            || c.Authority.ShippingSelectionRevision != request.Selections.ShippingSelectionRevision
            || c.Authority.CurrentApprovedPolicy != c.Owner.Header.Policy
            || c.Authority.BaselineFingerprint != c.Owner.InvocationBaselineFingerprint
            || c.Capacity.BaselineFingerprint != c.Authority.BaselineFingerprint || c.Capacity.Currency != c.Authority.Currency
            || c.Candidates is null || c.Gifts is null || c.Shipping is null || c.Deferred is null
            || c.Funding is null || c.CapacityOwner is null) return false;
        return c.Owner.Header == new CampaignPlanHeader(scope, new(actor, customer, null), request.CartId, request.CartVersion,
            request.CheckoutId, request.OrderIntentId, expected.Currency, expected.CurrencyScale,
            new(request.PolicyVersion, expected.PolicyFingerprint), expected.Generation, expected.AcceptedFrom, expected.AcceptedUntil);
    }

    internal static string Fingerprint(CampaignPolicyScope scope, Guid actor, ReservePromotionClaimRequest x,
        PromotionAcceptedReserveIdentity expected, CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        using var w = new CampaignCanonicalWriter("tooba.promotion.owner.accepted-facts.v1", budget, ct);
        w.Scope(scope); w.Id(actor); w.Id(x.OperationId); w.Id(x.ClaimId); w.Id(x.CheckoutId); w.Id(x.OrderIntentId);
        w.Id(x.CartId); w.Number(x.CartVersion); w.Number(x.IntentSchemaVersion);
        w.Text(x.AcceptedPlanFingerprint); w.Number(x.PolicyVersion); w.Text(expected.PolicyFingerprint);
        w.Text(expected.PlanId); w.Number(expected.Generation); w.Text(expected.Currency); w.Number(expected.CurrencyScale);
        w.Time(expected.AcceptedFrom); w.Time(expected.AcceptedUntil); w.Text(expected.AcceptanceReference);
        w.Text(x.Selections.Payment?.Currency); w.Id(x.Selections.Payment?.MethodId);
        w.Number(x.Selections.ShippingSelectionRevision); w.Id(x.Selections.ProtectedCouponReference);
        foreach (var g in w.SortedUnique(x.Selections.Gifts, g => (g.CampaignId, g.RevisionId, g.BenefitId, g.RowId),
            Comparer<(Guid, Guid, Guid, Guid)>.Default))
        { w.Id(g.CampaignId); w.Id(g.RevisionId); w.Text(g.TermsFingerprint); w.Id(g.BenefitId); w.Id(g.RowId);
          w.Id(g.EffectiveCommitmentId); w.Text(g.CompositionFingerprint); }
        return w.Complete();
    }

    public Task<CampaignAcceptedPlanFacts?> AssembleAsync(PromotionDbContext db, ReservePromotionClaimRequest request,
        PromotionAcceptedReserveIdentity expected, CampaignRewardBatchPreparation preparation,
        CampaignCompositionPartitionInput partition, string partitionVersion, CampaignAcceptedOwnerAssembly preflight,
        CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var context = commerce.Current; var store = stores.Current; var actor = user.UserId;
        if (preparation.CompositionProjection is not { Scope: not null } current
            || current.Scope != preflight.Capture.Authority.Scope || actor is not Guid buyer || buyer == Guid.Empty
            || !user.IsAuthenticated || System.Transactions.Transaction.Current is not null
            || db.Database.CurrentTransaction is not null || db.ChangeTracker.Entries().Any()
            || !CampaignEconomicScopeAuthority.Matches(current.Scope, context, store))
            return Task.FromResult<CampaignAcceptedPlanFacts?>(null);
        var facts = Assemble(preflight, request, expected, current, partition, preparation, partitionVersion, budget, ct);
        return Task.FromResult(ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && user.IsAuthenticated && user.UserId == actor ? facts : null);
    }
}
