using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Scenario facts are signed by the existing independent owner, with an expressly different
// purpose/key. The scenario namespace and time must never enter an actual Cart/Checkout,
// publication, coupon admission, claim or accepted-facts reader.
internal sealed record PromotionOwnerScenarioDocument(string Purpose, string RequestFingerprint,
    string ApprovalReference, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil,
    CampaignRewardSnapshotTerms Terms, PromotionOwnerCandidateCapture Candidate,
    IReadOnlyList<EligibilityPurchase> Paid, QuantityRoundingMode Rounding, string PaidMaterialFingerprint,
    IReadOnlyList<Guid> MatchedLineIds, IReadOnlyList<Guid> AuthorizedPaidSellers,
    CampaignCompositionAuthorityFacts Authority, CampaignCompositionCapacitySnapshot Capacity,
    IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof> SetPriceProofs,
    IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof> EconomicBundleProofs,
    IReadOnlyList<CampaignSelectedGiftOwnerEvidence> Gifts, CampaignSelectedShippingOwnerEvidence Shipping,
    IReadOnlyList<CampaignSelectedDeferredOwnerEvidence> Deferred,
    IReadOnlyList<CampaignSelectedFundingOwnerEvidence> Funding, CampaignSelectedCapacityOwnerEvidence CapacityOwner)
{
    public override string ToString() => "[hypothetical scenario facts]";
}

internal sealed class PromotionHypotheticalScenarioReader(ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext stores, ICurrentAuthenticatedUser user, IClock clock,
    CampaignRewardEvaluationSettings settings, PromotionOwnerApprovalProjection approvals,
    PromotionOwnerPolicyCatalog policies) : ICampaignHypotheticalScenarioReader
{
    internal static string Fingerprint(CampaignPolicyScope scope, Guid actor, int channel,
        CampaignContractSnapshot snapshot, CampaignHypotheticalScenarioInput input,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        using var writer = new CampaignCanonicalWriter("tooba.promotion.owner.scenario-facts.v1", budget, token);
        writer.Scope(scope); writer.Id(actor); writer.Number(channel); writer.Id(snapshot.CampaignId);
        writer.Id(snapshot.RevisionId); writer.Number(snapshot.CampaignRevision); writer.Number(snapshot.RevisionNumber);
        writer.Text(snapshot.TermsFingerprint); writer.Text(snapshot.Lifecycle);
        writer.Id(input.ScenarioId); writer.Time(input.EvaluatedAt);
        return writer.Complete();
    }

    public async Task<CampaignHypotheticalScenarioRead?> ReadAsync(CampaignContractSnapshot snapshot,
        CampaignHypotheticalScenarioInput input, Guid actor, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var budget = new CampaignRewardWorkBudget(settings);
        try
        {
            var context = commerce.Current; var store = stores.Current;
            var scope = CampaignEconomicScopeAuthority.Resolve(context, store);
            if (scope is null || store is null || actor == Guid.Empty || snapshot.Document is null
                || snapshot.RevisionId is not Guid revision || revision == Guid.Empty || snapshot.RevisionNumber <= 0
                || snapshot.Market != scope.Market || input.ScenarioId == Guid.Empty
                || input.EvaluatedAt == default || input.EvaluatedAt.Offset != TimeSpan.Zero || input.EvaluatedAt.UtcTicks % 10 != 0
                || !Enum.TryParse<SalesChannel>(store.SalesChannel, true, out var channel)
                || !Enum.IsDefined(channel) || !string.Equals(channel.ToString(), store.SalesChannel?.Trim(), StringComparison.OrdinalIgnoreCase))
                return null;
            bool Current() => System.Transactions.Transaction.Current is null && user.IsAuthenticated && user.UserId == actor
                && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
                && CampaignEconomicScopeAuthority.Matches(scope, context, store);
            if (!Current()) return null;
            var key = Fingerprint(scope, actor, (int)channel, snapshot, input, budget, token);
            var doc = await approvals.ReadAsync<PromotionOwnerScenarioDocument>(key, "scenario-facts", budget, token);
            bool Fresh() => doc is not null && Current() && doc.Purpose == "scenario-facts" && doc.RequestFingerprint == key
                && PromotionOwnerApprovalProjection.Window(doc.ApprovalReference, doc.ValidFrom, doc.ValidUntil, clock.UtcNow);
            if (!Fresh() || doc is null) return null;
            var policy = await policies.ReadCurrentAsync(scope, budget, token);
            if (!Fresh() || policy is null || !policy.IsCurrent(doc.Authority?.CurrentApprovedPolicy, scope, input.EvaluatedAt))
                return new(CampaignCompositionStatus.PolicyBlocked);
            var calculated = Calculate(snapshot, input, scope, (int)channel, policy, doc, budget, token);
            // The owner validity window is real wall-clock time, distinct from the hypothetical evaluation time.
            return Fresh() && policy.IsCurrent(policy.Identity, scope, clock.UtcNow)
                ? calculated with
                {
                    ValidFrom = doc.ValidFrom > policy.EffectiveFrom ? doc.ValidFrom : policy.EffectiveFrom,
                    ValidUntil = doc.ValidUntil < policy.EffectiveTo ? doc.ValidUntil : policy.EffectiveTo
                } : null;
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return new(CampaignCompositionStatus.ResourceLimit);
        }
        catch (Exception ex) when (ex is ContractOperationException or ArgumentException or OverflowException
            or NullReferenceException or InvalidOperationException)
        {
            token.ThrowIfCancellationRequested();
            return new(CampaignCompositionStatus.IncompleteFacts);
        }
    }

    private static CampaignHypotheticalScenarioRead Calculate(CampaignContractSnapshot snapshot,
        CampaignHypotheticalScenarioInput input, CampaignPolicyScope scope, int channel,
        CampaignCompositionPolicySnapshot policy, PromotionOwnerScenarioDocument doc,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        CampaignHypotheticalScenarioRead Incomplete() => new(CampaignCompositionStatus.IncompleteFacts);
        var a = doc.Authority; var c = doc.Candidate; var terms = doc.Terms; var at = input.EvaluatedAt;
        var id = new CampaignCompositionCandidateId(snapshot.CampaignId, snapshot.RevisionId!.Value);
        if (a is not { Complete: true, Resources: not null } || a.Scope != scope || a.CartId != input.ScenarioId
            || a.CartVersion <= 0 || a.EvaluatedAt != at || a.SalesChannel != channel
            || a.Currency.Code != snapshot.Currency || a.CurrentApprovedPolicy != policy.Identity
            || doc.Capacity is not { Complete: true, Entries: not null } || doc.Capacity.Currency != a.Currency
            || doc.Capacity.BaselineFingerprint != a.BaselineFingerprint || c is null || c.Id != id
            || c.CommercialRevision != snapshot.RevisionNumber || c.TermsFingerprint != snapshot.TermsFingerprint
            || terms is null || terms.CampaignId != id.CampaignId || terms.RevisionId != id.RevisionId
            || terms.TermsFingerprint != snapshot.TermsFingerprint || terms.SellerPartyId != snapshot.SellerPartyId
            || terms.CurrencyScale != a.Currency.Scale || terms.Gifts is null || doc.Paid is not { Count: > 0 }
            || doc.MatchedLineIds is null || doc.AuthorizedPaidSellers is null || c.InvariantClaims is null
            || c.RequiredGates is null || c.GateEvidence is null || doc.SetPriceProofs is null
            || doc.EconomicBundleProofs is null || doc.Gifts is null || doc.Shipping is null || doc.Deferred is null
            || doc.Funding is null || doc.CapacityOwner is null) return Incomplete();

        // Never turn a hypothetical code into a durable protected-coupon admission.
        // A code-dependent scenario stays blocked until its scenario-specific authority exists.
        if (terms.HasCoupon || snapshot.Document!.Limits?.ClaimPolicy == "code"
            || snapshot.Document.Limits?.CouponCode is not null)
            return new(CampaignCompositionStatus.PolicyBlocked);
        // Persisted authoring terms win over all supplied terms. Re-encode in memory only;
        // the signed authored material digest must match the exact persisted revision.
        terms = terms with { Document = snapshot.Document };
        budget.ChargeWork((long)doc.Paid.Count + c.RequiredGates.Count + terms.Document.Benefits.Count
            + doc.MatchedLineIds.Count + doc.AuthorizedPaidSellers.Count + c.InvariantClaims.Count);
        var encoded = CampaignRewardSnapshotCodec.Encode(terms);
        budget.ChargePayload(4L * encoded.Payload.Length);
        if (encoded.PayloadHash != c.PayloadHash) return Incomplete();
        var required = CampaignRewardExecutionGatePolicy.FromTerms(terms, scope.Edition == ToobaEdition.Marketplace);
        if (!c.RequiredGates.ToHashSet(StringComparer.Ordinal).IsSupersetOf(required))
            return new(CampaignCompositionStatus.PolicyBlocked);
        var gateContext = new CampaignGateContext(id.CampaignId, id.RevisionId, c.CommercialRevision, scope, policy.Identity, at);
        var verifiers = PromotionOwnerGateCatalog.Bind(c.GateEvidence, gateContext, policy,
            policy.EffectiveFrom, policy.EffectiveTo, budget, token);
        if (verifiers is null) return new(CampaignCompositionStatus.PolicyBlocked);
        var report = CampaignExecutionGatePolicy.Evaluate(gateContext, policy, c.RequiredGates, verifiers, budget, token);
        if (!report.AllSatisfied) return new(CampaignCompositionStatus.PolicyBlocked);
        var basis = CampaignSelectedMerchandiseBasisCompiler.Prepare(scope, a.CartId, a.CartVersion,
            at, a.Currency.Code, a.Currency.Scale, doc.Rounding, doc.Paid, budget, token).Basis;
        if (basis is null || basis.StableMaterialFingerprint != doc.PaidMaterialFingerprint) return Incomplete();
        if (at < snapshot.EffectiveFrom || snapshot.EffectiveTo is { } until && at >= until)
            return new(CampaignCompositionStatus.NoEligible);

        var candidate = new CampaignCompositionCandidate(id, c.CommercialRevision, c.TermsFingerprint, a.Currency,
            snapshot.SellerPartyId, snapshot.CombinableWithCampaigns, terms.Document.Benefits.Select(b => b.BenefitId).ToArray(),
            doc.MatchedLineIds, doc.AuthorizedPaidSellers, c.InvariantClaimsComplete, c.InvariantClaims,
            c.RequiredGates, report, c.SelectionOrder);
        var source = new CampaignSelectedMerchandiseCampaign(candidate, terms, doc.SetPriceProofs,
            doc.EconomicBundleProofs, encoded.PayloadHash);
        var evidence = new CampaignSelectedCompositionEvidence(basis, [source], doc.Gifts, doc.Shipping,
            doc.Deferred, doc.Funding, doc.CapacityOwner);
        var result = CampaignCompositionPolicy.EvaluateSelected(new(true, [candidate]), a, doc.Capacity,
            policy, evidence, budget, token);
        if (result.Result.Status != CampaignCompositionStatus.Evaluated) return new(result.Result.Status);
        var economics = CampaignQuoteProjection.ProjectEconomics(result, evidence, budget, token);
        if (economics is null || economics.CampaignId != id.CampaignId || economics.RevisionId != id.RevisionId
            || economics.CommercialRevision != snapshot.RevisionNumber || economics.TermsFingerprint != snapshot.TermsFingerprint)
            return Incomplete();
        return new(CampaignCompositionStatus.Evaluated, CampaignSimulatorProjection.Project(economics.Currency.Code,
            economics.Currency.Scale, economics.MerchandiseOriginalMinor, economics.MerchandiseNetMinor,
            economics.ShippingOriginalMinor, economics.ShippingNetMinor, economics.Lines, economics.ShippingGroups,
            economics.Gifts, economics.DeferredAwards, basis, budget, token));
    }
}
