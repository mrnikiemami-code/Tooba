using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Party.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Durable S11 contract revision store: frozen document persistence, lifecycle and scope digest.</summary>
internal sealed class CampaignContractStore(PromotionDbContext db, IClock clock, IIdGenerator ids,
    IPromotionUseCaseGuard guard, ICommercialPartnerRegistry partners,
    IOfferGiftEligibilityLookup giftEligibility, IOfferLookupGateway offers,
    IOfferBundleLookup bundles, IPromotionItemScopeResolver scopeResolver,
    ICurrentEdition? edition = null, IPartyActorLookup? partyActors = null) : ICampaignContractStore
{
    private const string ZeroFingerprint = "0000000000000000000000000000000000000000000000000000000000000000";

    private sealed record ResolvedReferences(
        IReadOnlySet<Guid> EligiblePartnerIds,
        IReadOnlyDictionary<Guid, Guid> OfferSuppliers,
        IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference> Bundles);

    // Persisted target-predicate scope bound to a contract revision, plus its canonical member groups
    // and the readable seller-facing condition tree derived from the same frozen conditions.
    private sealed record PersistedScope(
        PromotionItemScopeSpec Spec,
        IReadOnlyList<CampaignParticipationScopeGroup> Groups,
        CampaignParticipationConditionSummary Conditions);

    private sealed record TargetLeaf(string Fact, string Operator, IReadOnlyList<Guid> Ids);

    private readonly record struct ValuationTarget(BenefitInput Benefit, GiftRowInput Row, TierInput? Tier);

    private sealed record RevisionChildRows(
        CampaignBenefit[] Benefits,
        CampaignBenefitGiftItem[] GiftItems,
        CampaignBenefitSetPriceTarget[] Targets,
        CampaignBenefitCombinationItem[] Combos,
        CampaignBenefitShippingMethod[] Shipping,
        CampaignBenefitTier[] Tiers,
        CampaignBenefitTierComponent[] TierComponents,
        CampaignBenefitTierGift[] TierGifts,
        CampaignFundingPlan[] Plans,
        CampaignFundingAllocation[] Allocations,
        CampaignGiftValuation[] Valuations,
        CampaignLimits? Limits,
        CampaignBenefitCap[] BenefitCaps,
        CampaignTierCap[] TierCaps,
        CampaignFunderLimit[] FunderLimits);

    /// <summary>Promotion infrastructure public member.</summary>
    public async Task<CampaignContractSnapshot> GetAsync(PromotionCampaignScope scope, CancellationToken token)
    {
        if (scope.CampaignId == Guid.Empty || scope.CallerSellerId == Guid.Empty) Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var campaign = await RequireCampaignAsync(scope, false, token);
        var revision = await db.Set<CampaignContractRevision>().AsNoTracking()
            .Where(x => x.CampaignId == campaign.CampaignId)
            .OrderByDescending(x => x.RevisionNumber)
            .FirstOrDefaultAsync(token);
        var document = revision is null ? null : await ReadDocumentAsync(revision, token);
        await tx.CommitAsync(token);
        return ToSnapshot(campaign, revision, document);
    }

    /// <summary>Promotion infrastructure public member.</summary>
    public async Task<CampaignParticipationTerms?> GetParticipationTermsAsync(Guid campaignId,
        long revisionNumber, CancellationToken token)
    {
        if (campaignId == Guid.Empty || revisionNumber < 1) return null;
        var campaign = await db.Set<CommercialCampaign>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId, token);
        if (campaign is null) return null;
        var revision = await db.Set<CampaignContractRevision>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId && x.RevisionNumber == revisionNumber,
                token);
        if (revision is null) return null;
        try
        {
            var document = await ReadDocumentAsync(revision, token, verifyFingerprint: true);
            var persisted = await BuildPersistedScopeAsync(campaign, token);
            return new CampaignParticipationTerms(revision.RevisionId, revision.RevisionNumber,
                revision.Lifecycle, revision.Currency, revision.Market, revision.EffectiveFrom,
                revision.EffectiveTo, revision.ParticipationDeadline, revision.TermsFingerprint,
                document, persisted.Groups, persisted.Conditions);
        }
        catch (ContractOperationException)
        {
            // A persisted fingerprint or scope that no longer verifies must never be presented
            // to a seller as current consent terms.
            return null;
        }
    }

    /// <summary>Promotion infrastructure public member.</summary>
    public async Task<CampaignContractSnapshot> SaveDraftAsync(PromotionCampaignScope scope, long expectedRevision,
        string name, DateTimeOffset effectiveFrom, DateTimeOffset? effectiveTo, string? market,
        CampaignContractDocument document, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        if (scope.CampaignId == Guid.Empty || scope.CallerSellerId == Guid.Empty || document is null) Invalid();

        var normalized = NormalizeDocument(document);
        var from = Canonical(effectiveFrom);
        DateTimeOffset? to = effectiveTo is { } endValue ? Canonical(endValue) : null;
        var marketValue = market?.Trim();
        if (marketValue is { Length: 0 }) Invalid();

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
            var campaign = await RequireCampaignAsync(scope, true, token);
            if (campaign.Revision != expectedRevision)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            if (!campaign.BindMarket(marketValue ?? campaign.Market)) Invalid();
            var effectiveMarket = campaign.Market;

            var latest = await db.Set<CampaignContractRevision>()
                .Where(x => x.CampaignId == campaign.CampaignId)
                .OrderByDescending(x => x.RevisionNumber)
                .FirstOrDefaultAsync(token);
            var now = Canonical(clock.UtcNow);
            var previousDocument = latest is null ? null : await ReadDocumentAsync(latest, token);
            Dictionary<Guid, Guid>? previousGiftSuppliers = null;
            if (latest is not null)
            {
                var storedGifts = await db.Set<CampaignBenefitGiftItem>().AsNoTracking()
                    .Where(x => x.RevisionId == latest.RevisionId).ToArrayAsync(token);
                previousGiftSuppliers = storedGifts.Where(x => x.SupplierPartyId is not null)
                    .ToDictionary(x => x.GiftItemId, x => x.SupplierPartyId!.Value);
            }
            // A browser may echo a server-approved valuation, never manufacture, edit, or keep
            // an approval whose material facts or effective funding changed.
            normalized = ReconcileValuationEchoes(latest, normalized, previousDocument, now);
            var references = await ResolveReferencesAsync(normalized, campaign.SellerPartyId, token);
            normalized = InvalidateStaleValuations(normalized, references, previousGiftSuppliers);
            // The immutable predecessor retains every physical row. The successor must own new
            // keys, including all internal references, rather than replaying the old primary keys.
            if (latest is not { IsDraft: true })
                normalized = CampaignContractRevisionIdentity.Clone(normalized, ids.NewId);
            var scopeMaterial = await BuildScopeMaterialAsync(campaign.CampaignId, token);

            var targetRevisionId = latest switch
            {
                null => ids.NewId(),
                { IsDraft: true } => latest.RevisionId,
                _ => ids.NewId(),
            };
            var targetNumber = latest switch
            {
                null => 1L,
                { IsDraft: true } => latest.RevisionNumber,
                _ => latest.RevisionNumber + 1,
            };
            CampaignContractRevision revision;
            if (latest is { IsDraft: true })
            {
                revision = latest;
                revision.UpdateDraft(name ?? "", effectiveMarket, normalized.Currency, from, to,
                    normalized.ParticipationDeadline, ZeroFingerprint, now);
            }
            else
            {
                revision = CampaignContractRevision.CreateDraft(targetRevisionId, campaign.CampaignId, targetNumber,
                    name ?? "", campaign.SellerPartyId, effectiveMarket, normalized.Currency, from, to,
                    normalized.ParticipationDeadline, ZeroFingerprint, now);
            }

            var benefitRows = new List<CampaignBenefit>();
            var giftRows = new List<CampaignBenefitGiftItem>();
            var targetRows = new List<CampaignBenefitSetPriceTarget>();
            var comboRows = new List<CampaignBenefitCombinationItem>();
            var shippingRows = new List<CampaignBenefitShippingMethod>();
            var tierRows = new List<CampaignBenefitTier>();
            var tierComponentRows = new List<CampaignBenefitTierComponent>();
            var tierGiftRows = new List<CampaignBenefitTierGift>();
            var valuationRows = new List<CampaignGiftValuation>();
            var benefitCapRows = new List<CampaignBenefitCap>();
            var tierCapRows = new List<CampaignTierCap>();
            var planRows = new List<CampaignFundingPlan>();
            var allocationRows = new List<CampaignFundingAllocation>();
            var funderLimitRows = new List<CampaignFunderLimit>();

            var benefitOrder = 0;
            foreach (var b in normalized.Benefits)
            {
                var benefit = CampaignBenefit.Create(targetRevisionId, benefitOrder++, b, now);
                benefitRows.Add(benefit);
                var giftOrder = 0;
                foreach (var g in b.GiftItems)
                {
                    Guid? supplier = null;
                    if (g.RowKind == "offer" && g.OfferId is { } offerId
                        && references.OfferSuppliers.TryGetValue(offerId, out var offerSeller))
                        supplier = offerSeller;
                    else if (g.RowKind == "bundle" && g.BundleId is { } bundleId
                        && g.BundleRevision is { } bundleRevision
                        && references.Bundles.TryGetValue(new BundleRevisionKey(bundleId, bundleRevision),
                            out var bundleDefinition))
                        supplier = bundleDefinition.SellerPartyId;
                    if (supplier is null) Invalid();
                    giftRows.Add(CampaignBenefitGiftItem.Create(targetRevisionId, benefit.BenefitId, giftOrder++, g,
                        supplier));
                }
                var targetOrder = 0;
                foreach (var t in b.SetPriceTargets)
                    targetRows.Add(CampaignBenefitSetPriceTarget.Create(targetRevisionId, benefit.BenefitId,
                        targetOrder++, t));
                var comboOrder = 0;
                foreach (var c in b.CombinationItems)
                    comboRows.Add(CampaignBenefitCombinationItem.Create(targetRevisionId, benefit.BenefitId,
                        comboOrder++, c));
                var methodOrder = 0;
                foreach (var method in b.ShippingMethods)
                    shippingRows.Add(CampaignBenefitShippingMethod.Create(targetRevisionId, benefit.BenefitId,
                        methodOrder++, method));
                var tierOrder = 0;
                foreach (var t in b.Tiers)
                {
                    var tier = CampaignBenefitTier.Create(targetRevisionId, benefit.BenefitId, tierOrder++, t);
                    tierRows.Add(tier);
                    var componentOrder = 0;
                    foreach (var c in t.Components)
                        tierComponentRows.Add(CampaignBenefitTierComponent.Create(targetRevisionId, tier.TierId,
                            componentOrder++, c));
                    var tierGiftOrder = 0;
                    foreach (var g in t.Gifts)
                        tierGiftRows.Add(CampaignBenefitTierGift.Create(targetRevisionId, tier.TierId,
                            tierGiftOrder++, g));
                    foreach (var cap in t.Caps)
                        tierCapRows.Add(CampaignTierCap.Create(targetRevisionId, tier.TierId, cap));
                }
                foreach (var cap in b.Caps)
                    benefitCapRows.Add(CampaignBenefitCap.Create(targetRevisionId, cap));
                foreach (var v in b.GiftValuations)
                    valuationRows.Add(CampaignGiftValuation.Create(targetRevisionId, v, now));
            }
            foreach (var p in normalized.FundingPlans)
            {
                var plan = CampaignFundingPlan.Create(targetRevisionId, p, now);
                planRows.Add(plan);
                var allocationOrder = 0;
                foreach (var a in p.Allocations)
                    allocationRows.Add(CampaignFundingAllocation.Create(targetRevisionId, plan.PlanId,
                        allocationOrder++, a));
            }
            CampaignLimits? limitsRow = null;
            if (normalized.Limits is { } limitsInput)
            {
                limitsRow = CampaignLimits.Create(targetRevisionId, limitsInput, now);
                foreach (var f in limitsInput.FunderLimits)
                    funderLimitRows.Add(CampaignFunderLimit.Create(targetRevisionId, f));
            }

            var fingerprint = CampaignContractFingerprint.Compute(scopeMaterial, revision, benefitRows, giftRows,
                targetRows, comboRows, shippingRows, tierRows, tierComponentRows, tierGiftRows, planRows,
                allocationRows, valuationRows, limitsRow, benefitCapRows, tierCapRows, funderLimitRows);
            revision.UpdateDraft(name ?? "", effectiveMarket, normalized.Currency, from, to,
                normalized.ParticipationDeadline, fingerprint, now);

            campaign.UpdateContractDraft(expectedRevision, name ?? "", from, to, now);
            if (latest is not null && !latest.IsDraft)
            {
                if (latest.Lifecycle is CampaignContractLifecycles.Confirmed or CampaignContractLifecycles.Published
                    or CampaignContractLifecycles.Active)
                {
                    var fromStatus = latest.Lifecycle;
                    latest.TransitionTo(CampaignContractLifecycles.Superseded, now);
                    db.Set<CampaignContractTransition>().Add(CampaignContractTransition.Create(ids.NewId(),
                        latest.RevisionId, fromStatus, CampaignContractLifecycles.Superseded, null,
                        "superseded_by_revision_" + targetNumber.ToString(CultureInfo.InvariantCulture), now,
                        latest.TermsFingerprint));
                }
                // A material change invalidates consent: open letters for the replaced revision are superseded
                // in the same transaction as the new draft revision.
                var openRequests = await db.CampaignParticipationRequests
                    .Where(x => x.CampaignId == campaign.CampaignId
                        && x.Status == CampaignParticipationStatuses.Pending)
                    .ToListAsync(token);
                foreach (var open in openRequests) open.SupersedeIfOpen(now);
            }
            if (latest is not { IsDraft: true })
                db.Set<CampaignContractRevision>().Add(revision);
            await db.SaveChangesAsync(token);

            if (latest is { IsDraft: true })
                await DeleteRevisionChildrenAsync(targetRevisionId, token);

            db.Set<CampaignBenefit>().AddRange(benefitRows);
            db.Set<CampaignBenefitGiftItem>().AddRange(giftRows);
            db.Set<CampaignBenefitSetPriceTarget>().AddRange(targetRows);
            db.Set<CampaignBenefitCombinationItem>().AddRange(comboRows);
            db.Set<CampaignBenefitShippingMethod>().AddRange(shippingRows);
            db.Set<CampaignBenefitTier>().AddRange(tierRows);
            db.Set<CampaignBenefitTierComponent>().AddRange(tierComponentRows);
            db.Set<CampaignBenefitTierGift>().AddRange(tierGiftRows);
            db.Set<CampaignGiftValuation>().AddRange(valuationRows);
            db.Set<CampaignBenefitCap>().AddRange(benefitCapRows);
            db.Set<CampaignTierCap>().AddRange(tierCapRows);
            db.Set<CampaignFundingPlan>().AddRange(planRows);
            db.Set<CampaignFundingAllocation>().AddRange(allocationRows);
            db.Set<CampaignFunderLimit>().AddRange(funderLimitRows);
            if (limitsRow is not null) db.Set<CampaignLimits>().Add(limitsRow);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);

            var snapshotDocument = BuildDocument(revision.Currency, revision.ParticipationDeadline,
                benefitRows.ToArray(), giftRows.ToArray(), targetRows.ToArray(), comboRows.ToArray(),
                shippingRows.ToArray(), tierRows.ToArray(), tierComponentRows.ToArray(), tierGiftRows.ToArray(),
                planRows.ToArray(), allocationRows.ToArray(), valuationRows.ToArray(), limitsRow,
                benefitCapRows.ToArray(), tierCapRows.ToArray(), funderLimitRows.ToArray());
            return ToSnapshot(campaign, revision, snapshotDocument);
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.UniqueViolation } }
            || ex is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure })
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>Promotion infrastructure public member.</summary>
    public async Task<CampaignContractTransitionResult> TransitionAsync(PromotionCampaignScope scope,
        long expectedRevision, Guid revisionId, string nextStatus, string? reason, Guid? actorPartyId,
        CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        if (scope.CampaignId == Guid.Empty || scope.CallerSellerId == Guid.Empty || revisionId == Guid.Empty
            || string.IsNullOrWhiteSpace(nextStatus) || !CampaignContractLifecycles.All.Contains(nextStatus))
            Invalid();

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
            var campaign = await RequireCampaignAsync(scope, true, token);
            if (campaign.Revision != expectedRevision)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            var revision = await db.Set<CampaignContractRevision>()
                .SingleOrDefaultAsync(x => x.RevisionId == revisionId && x.CampaignId == campaign.CampaignId,
                    token)
                ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
            var latestId = await db.Set<CampaignContractRevision>().AsNoTracking()
                .Where(x => x.CampaignId == campaign.CampaignId)
                .OrderByDescending(x => x.RevisionNumber)
                .Select(x => (Guid?)x.RevisionId)
                .FirstOrDefaultAsync(token);
            if (latestId != revision.RevisionId) Invalid();
            if (revision.Lifecycle == nextStatus) Invalid();
            if (!CampaignContractLifecycles.IsAllowedTransition(revision.Lifecycle, nextStatus)) Invalid();

            var now = Canonical(clock.UtcNow);
            var advancingTerms = nextStatus is CampaignContractLifecycles.Confirmed
                or CampaignContractLifecycles.Published or CampaignContractLifecycles.Active;
            var document = await ReadDocumentAsync(revision, token, verifyFingerprint: advancingTerms);
            var participationConfirmation = false;
            if (nextStatus == CampaignContractLifecycles.Confirmed)
            {
                if (RequiresSellerParticipation(campaign)
                    && (revision.ParticipationDeadline is not { } deadline
                        || deadline <= now || deadline >= revision.EffectiveFrom))
                    throw new ContractOperationException(PromotionErrorCodes.CampaignConfirmRejected);
                var references = await ValidateFrozenReferencesAsync(revision, document, token);
                if (RequiresSellerParticipation(campaign))
                {
                    var responseDeadline = revision.ParticipationDeadline!.Value;
                    var recipients = await ResolveParticipationRecipientsAsync(campaign, revision, document,
                        references, token);
                    // Confirmation binds consent to the frozen contract revision number, deadline, terms
                    // fingerprint and the server-resolved recipient set; the browser supplies none of them.
                    campaign.ConfirmContract(expectedRevision, revision.RevisionNumber, responseDeadline,
                        revision.TermsFingerprint, now);
                    var openRequests = await db.CampaignParticipationRequests
                        .Where(x => x.CampaignId == campaign.CampaignId
                            && x.CampaignRevision != revision.RevisionNumber
                            && x.Status == CampaignParticipationStatuses.Pending)
                        .ToListAsync(token);
                    foreach (var open in openRequests) open.SupersedeIfOpen(now);
                    foreach (var recipient in recipients)
                    {
                        db.CampaignParticipationRequests.Add(CampaignParticipationRequest.Create(ids.NewId(),
                            campaign.CampaignId, revision.RevisionNumber, recipient.Key, recipient.Value,
                            responseDeadline, revision.TermsFingerprint, revision.Name, revision.EffectiveFrom,
                            revision.EffectiveTo, now));
                    }
                    participationConfirmation = true;
                }
            }
            // Contract confirmation freezes terms, but does not manufacture seller consent.
            // The existing participation workflow cannot yet accept these contract terms; keep its
            // owner gate closed instead of treating an empty/stale request set as authorization.
            if (RequiresSellerParticipation(campaign)
                && (nextStatus is CampaignContractLifecycles.Published or CampaignContractLifecycles.Active))
                throw new ContractOperationException(nextStatus == CampaignContractLifecycles.Published
                    ? PromotionErrorCodes.CampaignPublish : PromotionErrorCodes.ActivateRejected);
            if (nextStatus is CampaignContractLifecycles.Published or CampaignContractLifecycles.Active)
            {
                var failure = nextStatus == CampaignContractLifecycles.Published
                    ? PromotionErrorCodes.CampaignPublish
                    : PromotionErrorCodes.ActivateRejected;
                try
                {
                    await ValidateFrozenReferencesAsync(revision, document, token);
                    await ValidateExternalFactsAsync(document, token);
                }
                catch (ContractOperationException)
                {
                    throw new ContractOperationException(failure);
                }
                var blockers = nextStatus == CampaignContractLifecycles.Published
                    ? CampaignContractRules.PublishBlockers(document)
                    : CampaignContractRules.ActivationBlockers(document);
                if (blockers.Count > 0) throw new ContractOperationException(failure);
            }
            if (nextStatus == CampaignContractLifecycles.Active)
            {
                if (now < revision.EffectiveFrom
                    || (revision.EffectiveTo is { } effectiveTo && now >= effectiveTo)
                    || (revision.ParticipationDeadline is { } deadline && now < deadline))
                    throw new ContractOperationException(PromotionErrorCodes.ActivateRejected);

            }
            if (nextStatus == CampaignContractLifecycles.Expired
                && (revision.EffectiveTo is not { } endAt || now < endAt))
                Invalid();

            var fromStatus = revision.Lifecycle;
            if (!participationConfirmation)
                campaign.BumpRevision(expectedRevision, now);
            revision.TransitionTo(nextStatus, now);
            var transition = CampaignContractTransition.Create(ids.NewId(), revision.RevisionId, fromStatus,
                nextStatus, actorPartyId, reason, now, revision.TermsFingerprint);
            db.Set<CampaignContractTransition>().Add(transition);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return new CampaignContractTransitionResult(ToSnapshot(campaign, revision, document),
                transition.TransitionId);
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.UniqueViolation } }
            || ex is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure })
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>Promotion infrastructure public member.</summary>
    public async Task<CampaignContractSnapshot> ApproveGiftValuationAsync(PromotionCampaignScope scope,
        GiftValuationApprovalActor actor, GiftValuationApprovalRequest request, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        if (scope.CampaignId == Guid.Empty || scope.CallerSellerId == Guid.Empty || actor is null || request is null)
            Invalid();
        var authority = request.Authority;
        if (authority is not ("marketplace" or "supplier")) Invalid();
        if (request.Basis is not ("per_unit" or "per_package")) Invalid();
        if (request.RevisionId == Guid.Empty || request.ValuationId == Guid.Empty || request.BenefitId == Guid.Empty
            || request.AmountMinor <= 0 || request.ValidityDays is < 1) Invalid();
        var requestedCurrency = NormalizeCurrency(request.Currency);
        if (requestedCurrency.Length != 3 || requestedCurrency.Any(c => c is < 'A' or > 'Z')) Invalid();
        var agreement = NormalizeAgreement(request.AgreementRef);
        if (agreement is { Length: > 128 }) Invalid();

        // Only this operation may address a platform campaign by an authenticated supplier.
        // The normal campaign scope and every other authoring/read operation remain unchanged.
        if (actor.ActorUserId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.Missing);
        var canAddressPlatformGift = actor.SellerChannel
            && edition?.Current?.Edition == ToobaEdition.Marketplace;
        if (actor.SellerChannel && !canAddressPlatformGift
            && (actor.AuthenticatedSellerPartyId is not { } scopedSeller
                || scopedSeller == Guid.Empty || scope.CallerSellerId != scopedSeller))
            throw new ContractOperationException(PromotionErrorCodes.Missing);
        var externalSupplier = false;
        var supplierVerified = false;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
            var campaign = canAddressPlatformGift
                ? await db.Set<CommercialCampaign>().SingleOrDefaultAsync(x => x.CampaignId == scope.CampaignId
                    && (x.SellerPartyId == scope.CallerSellerId || x.SellerPartyId == null), token)
                    ?? throw new ContractOperationException(PromotionErrorCodes.Missing)
                : await RequireCampaignAsync(scope, true, token);
            externalSupplier = canAddressPlatformGift && campaign.SellerPartyId is null;
            if (campaign.Revision != request.ExpectedRevision)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            var latest = await db.Set<CampaignContractRevision>()
                .Where(x => x.CampaignId == campaign.CampaignId)
                .OrderByDescending(x => x.RevisionNumber)
                .FirstOrDefaultAsync(token);
            if (latest is null || latest.RevisionId != request.RevisionId || !latest.IsDraft)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);

            var document = await ReadDocumentAsync(latest, token, verifyFingerprint: true);
            var references = await ValidateFrozenReferencesAsync(latest, document, token);
            var benefit = document.Benefits.SingleOrDefault(x => x.BenefitId == request.BenefitId);
            var valuation = benefit?.GiftValuations.SingleOrDefault(x => x.ValuationId == request.ValuationId);
            if (benefit is null || valuation is null || valuation.BenefitId != benefit.BenefitId
                || valuation.Status != "pending_supplier")
                throw ContractRejected();
            var target = FindValuationTarget(document, valuation);
            if (target is null) throw ContractRejected();
            var resolvedSupplier = TryResolveGiftSupplier(target.Value.Row, references);
            if (resolvedSupplier is not { } supplierId || supplierId == Guid.Empty) throw ContractRejected();
            if (valuation.GiftItemId is { } giftItemId)
            {
                var storedSupplier = await db.Set<CampaignBenefitGiftItem>().AsNoTracking()
                    .Where(x => x.RevisionId == latest.RevisionId && x.GiftItemId == giftItemId)
                    .Select(x => (Guid?)x.SupplierPartyId).SingleOrDefaultAsync(token);
                if (storedSupplier != supplierId) throw ContractRejected();
            }
            var plan = EffectivePlan(document, benefit.BenefitId) ?? throw ContractRejected();
            var expectedAuthority = CampaignContractRules.ExpectedGiftValuationAuthority(plan.Allocations ?? []);
            if (!string.Equals(authority, expectedAuthority, StringComparison.Ordinal)) throw ContractRejected();
            if (!string.Equals(requestedCurrency, NormalizeCurrency(document.Currency), StringComparison.Ordinal)
                || !string.Equals(requestedCurrency, NormalizeCurrency(latest.Currency), StringComparison.Ordinal))
                throw ContractRejected();

            Guid authorityPartyId;
            Guid approvedByPartyId;
            if (actor.SellerChannel)
            {
                if (expectedAuthority != "supplier"
                    || actor.AuthenticatedSellerPartyId is not { } authenticatedSeller
                    || authenticatedSeller == Guid.Empty || authenticatedSeller != supplierId
                    || (scope.CallerSellerId is { } scopeSeller && scopeSeller != authenticatedSeller))
                    throw ContractRejected();
                // Scope admission alone is never authorization. The exact gift reference,
                // persisted supplier where present, and effective benefit funding have now
                // been independently checked against the authenticated seller.
                supplierVerified = true;
                authorityPartyId = supplierId;
                approvedByPartyId = supplierId;
            }
            else
            {
                var approvingParty = partyActors is null
                    ? null
                    : await partyActors.FindPartyIdByUserIdAsync(actor.ActorUserId, token);
                if (actor.ActorUserId == Guid.Empty || approvingParty is not { } adminParty
                    || adminParty == Guid.Empty)
                    throw ContractRejected();
                if (expectedAuthority == "marketplace")
                {
                    if (edition?.Current?.Edition != ToobaEdition.Marketplace) throw ContractRejected();
                    authorityPartyId = adminParty;
                    approvedByPartyId = adminParty;
                }
                else
                {
                    if (adminParty != supplierId) throw ContractRejected();
                    authorityPartyId = supplierId;
                    approvedByPartyId = adminParty;
                }
            }

            var now = Canonical(clock.UtcNow);
            var valuationRow = await db.Set<CampaignGiftValuation>()
                .SingleOrDefaultAsync(x => x.RevisionId == latest.RevisionId
                    && x.ValuationId == request.ValuationId, token)
                ?? throw ContractRejected();
            if (valuationRow.BenefitId != request.BenefitId) throw ContractRejected();
            valuationRow.Approve(authority, authorityPartyId, request.Basis, request.AmountMinor,
                requestedCurrency, request.ValidityDays, agreement, approvedByPartyId, now);

            var rows = await LoadRevisionChildrenTrackedAsync(latest.RevisionId, token);
            var scopeMaterial = await BuildScopeMaterialAsync(campaign.CampaignId, token);
            var fingerprint = CampaignContractFingerprint.Compute(scopeMaterial, latest, rows.Benefits,
                rows.GiftItems, rows.Targets, rows.Combos, rows.Shipping, rows.Tiers, rows.TierComponents,
                rows.TierGifts, rows.Plans, rows.Allocations, rows.Valuations, rows.Limits, rows.BenefitCaps,
                rows.TierCaps, rows.FunderLimits);
            latest.RefreshDraftFingerprint(fingerprint, now);
            campaign.BumpRevision(request.ExpectedRevision, now);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);

            var snapshotDocument = BuildDocument(latest.Currency, latest.ParticipationDeadline, rows.Benefits,
                rows.GiftItems, rows.Targets, rows.Combos, rows.Shipping, rows.Tiers, rows.TierComponents,
                rows.TierGifts, rows.Plans, rows.Allocations, rows.Valuations, rows.Limits, rows.BenefitCaps,
                rows.TierCaps, rows.FunderLimits);
            return ToSnapshot(campaign, latest, snapshotDocument);
        }
        catch (ContractOperationException) when (externalSupplier && !supplierVerified)
        {
            // Do not disclose a foreign platform campaign's revision, gift, funding or
            // validation state before proving ownership of this exact valuation.
            throw new ContractOperationException(PromotionErrorCodes.Missing);
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.UniqueViolation } }
            || ex is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure })
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private async Task<ResolvedReferences> ResolveReferencesAsync(CampaignContractDocument document,
        Guid? campaignSellerPartyId, CancellationToken token)
    {
        EnsureGlobalIdentifiers(document);
        var eligible = await ResolveEligiblePartnersAsync(PartnerIdsOf(document), token);
        CampaignContractRules.ValidateDocument(document, campaignSellerPartyId, eligible);

        var giftOfferIds = new HashSet<Guid>();
        var bundleKeys = new HashSet<BundleRevisionKey>();
        foreach (var b in document.Benefits)
        {
            foreach (var g in b.GiftItems) CollectGiftRow(g, giftOfferIds, bundleKeys);
            foreach (var t in b.Tiers)
                foreach (var g in t.Gifts) CollectGiftRow(g, giftOfferIds, bundleKeys);
            if (b.Family == "set_price" && b.SetPriceVariant == "bundle" && b.BundleId is { } setBundleId
                && b.BundleRevision is { } setBundleRevision)
                bundleKeys.Add(new BundleRevisionKey(setBundleId, setBundleRevision));
            foreach (var target in b.SetPriceTargets)
            {
                if (!string.Equals((target.Currency ?? "").Trim().ToUpperInvariant(), document.Currency,
                        StringComparison.Ordinal))
                    Invalid();
            }
        }

        var targetOfferIds = document.Benefits.SelectMany(b => b.SetPriceTargets).Select(t => t.OfferId).ToHashSet();
        var allOfferIds = giftOfferIds.Concat(targetOfferIds).Distinct().ToArray();
        var offerSuppliers = new Dictionary<Guid, Guid>();
        if (allOfferIds.Length > 0)
        {
            var resolved = await offers.FindOffersBatchAsync(allOfferIds, token)
                ?? new Dictionary<Guid, OfferReference>();
            var capabilities = await giftEligibility.GetOfferGiftEligibilityBatchAsync(allOfferIds, token)
                ?? new Dictionary<Guid, OfferGiftEligibilityFact>();
            foreach (var offerId in targetOfferIds)
                if (!resolved.TryGetValue(offerId, out var target) || target is null
                    || target.Status != OfferStatus.Active
                    || target.SellerPartyId == Guid.Empty
                    || (campaignSellerPartyId is { } owner && target.SellerPartyId != owner)
                    || !capabilities.TryGetValue(offerId, out var sale) || !sale.Exists || !sale.SaleCapable)
                    Invalid();
            foreach (var offerId in giftOfferIds)
            {
                if (!resolved.TryGetValue(offerId, out var offer) || offer is null || offer.SellerPartyId == Guid.Empty)
                    Invalid();
                offerSuppliers[offerId] = offer.SellerPartyId;
            }
            if (giftOfferIds.Count > 0)
            {
                foreach (var offerId in giftOfferIds)
                {
                    if (!capabilities.TryGetValue(offerId, out var fact) || !fact.Exists || !fact.GiftCapable
                        || !fact.EligibleForGift)
                        Invalid();
                }
            }
        }

        var resolvedBundles = new Dictionary<BundleRevisionKey, BundleDefinitionReference>();
        if (bundleKeys.Count > 0)
        {
            var definitions = await bundles.FindBundlesBatchAsync(bundleKeys.ToArray(), token)
                ?? new Dictionary<BundleRevisionKey, BundleDefinitionReference>();
            foreach (var key in bundleKeys)
            {
                if (!definitions.TryGetValue(key, out var definition) || definition is null
                    || definition.SellerPartyId == Guid.Empty
                    || !string.Equals((definition.Currency ?? "").Trim().ToUpperInvariant(), document.Currency,
                        StringComparison.Ordinal))
                    Invalid();
                resolvedBundles[key] = definition;
            }
            foreach (var b in document.Benefits)
            {
                if (b.Family == "set_price" && b.SetPriceVariant == "bundle" && b.BundleId is { } bundleId
                    && b.BundleRevision is { } bundleRevision
                    && resolvedBundles.TryGetValue(new BundleRevisionKey(bundleId, bundleRevision),
                        out var definition))
                {
                    if (campaignSellerPartyId is { } owner && definition.SellerPartyId != owner) Invalid();
                    var expectedMode = definition.CompositionMode == BundleCompositionMode.FixedAllOf
                        ? "fixed_all_of" : "choose_n";
                    if (!string.Equals(b.BundleCompositionMode, expectedMode, StringComparison.Ordinal)) Invalid();
                }
            }
        }

        return new ResolvedReferences(eligible, offerSuppliers, resolvedBundles);
    }

    // A reference that was valid in the draft can be revoked or change supplier before confirmation.
    // Do not advance a frozen document using different supplier facts from the original save.
    private async Task<ResolvedReferences> ValidateFrozenReferencesAsync(CampaignContractRevision revision,
        CampaignContractDocument document, CancellationToken token)
    {
        var references = await ResolveReferencesAsync(document, revision.SellerPartyId, token);
        var storedGifts = await db.Set<CampaignBenefitGiftItem>().AsNoTracking()
            .Where(x => x.RevisionId == revision.RevisionId).ToArrayAsync(token);
        foreach (var gift in storedGifts)
        {
            Guid? supplier = null;
            if (gift.OfferId is { } offerId && references.OfferSuppliers.TryGetValue(offerId, out var seller))
                supplier = seller;
            else if (gift.BundleId is { } bundleId && gift.BundleRevision is { } bundleRevision
                && references.Bundles.TryGetValue(new BundleRevisionKey(bundleId, bundleRevision), out var bundle))
                supplier = bundle.SellerPartyId;
            if (supplier is null || supplier != gift.SupplierPartyId) Invalid();
        }
        return references;
    }

    // The recipient population is derived only from persisted item-scope predicates and frozen
    // gift suppliers; a browser-supplied recipient list or scope digest is never trusted.
    private async Task<SortedDictionary<Guid, SortedSet<string>>> ResolveParticipationRecipientsAsync(
        CommercialCampaign campaign, CampaignContractRevision revision, CampaignContractDocument document,
        ResolvedReferences references, CancellationToken token)
    {
        var persisted = await BuildPersistedScopeAsync(campaign, token);
        IReadOnlyList<Guid> selling;
        try
        {
            selling = await scopeResolver.ListAllEligibleSellerIdsAsync(campaign.SellerPartyId,
                revision.Currency, persisted.Spec, token) ?? Array.Empty<Guid>();
        }
        catch (ContractOperationException)
        {
            throw ScopeRejected();
        }
        var recipients = new SortedDictionary<Guid, SortedSet<string>>();
        void Add(Guid sellerId, string role)
        {
            if (sellerId == Guid.Empty) return;
            if (!recipients.TryGetValue(sellerId, out var roles))
                recipients[sellerId] = roles = new SortedSet<string>(StringComparer.Ordinal);
            roles.Add(role);
        }
        foreach (var sellerId in selling) Add(sellerId, PromotionParticipationRoles.Selling);
        foreach (var supplier in GiftSuppliersOf(document, references))
            Add(supplier, PromotionParticipationRoles.GiftSupplier);
        if (recipients.Count == 0) throw ScopeRejected();
        return recipients;
    }

    private async Task<PersistedScope> BuildPersistedScopeAsync(CommercialCampaign campaign,
        CancellationToken token)
    {
        var rules = await db.Promotions.AsNoTracking()
            .Where(x => x.CampaignId == campaign.CampaignId && x.RuleSchemaVersion == 1)
            .OrderBy(x => x.PromotionId).ToArrayAsync(token);
        if (rules.Length == 0)
            return AllItemsScope();
        var ruleIds = rules.Select(x => x.PromotionId).ToArray();
        var draftVersionIds = await db.Set<PromotionVersion>().AsNoTracking()
            .Where(x => ruleIds.Contains(x.PromotionId) && x.State == "draft")
            .Select(x => x.PromotionVersionId).ToArrayAsync(token);
        if (draftVersionIds.Length == 0) throw ScopeRejected();
        var nodes = await db.Set<PromotionConditionNode>().AsNoTracking()
            .Where(x => draftVersionIds.Contains(x.PromotionVersionId))
            .OrderBy(x => x.Depth).ThenBy(x => x.SortOrder).ThenBy(x => x.NodeId).ToArrayAsync(token);
        var targetNodes = nodes.Where(x => x.NodeKind == "predicate" && x.PredicateFamily == "target")
            .ToArray();
        var scopedVersions = targetNodes.Select(x => x.PromotionVersionId).Distinct().ToArray();
        if (scopedVersions.Length > 1) throw ScopeRejected();
        var versionId = scopedVersions.Length == 1
            ? scopedVersions[0]
            : nodes.Length > 0 ? nodes[0].PromotionVersionId : Guid.Empty;
        if (versionId == Guid.Empty) throw ScopeRejected();
        var versionNodes = nodes.Where(x => x.PromotionVersionId == versionId).ToArray();
        var byId = versionNodes.ToDictionary(x => x.NodeId);
        var childrenByParent = versionNodes.Where(x => x.ParentNodeId is not null)
            .GroupBy(x => x.ParentNodeId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.SortOrder).ThenBy(x => x.NodeId).ToArray());
        var roots = versionNodes.Where(x => x.ParentNodeId is null).ToArray();
        if (roots.Length != 1 || roots[0].NodeKind != "group"
            || roots[0].GroupOperator is not ("all" or "any" or "not"))
            throw ScopeRejected();
        if (targetNodes.Length == 0)
        {
            // A single empty "all" root (created with the rule) is the all-items mode. Any other
            // conditionless tree is malformed and must fail closed.
            if (versionNodes.Length == 1 && roots[0].GroupOperator == "all") return AllItemsScope();
            throw ScopeRejected();
        }
        if (targetNodes.Select(x => x.PromotionVersionId).Distinct().Count() != 1) throw ScopeRejected();
        var conditions = BuildConditionSummary(roots[0], childrenByParent, excluding: false);

        var sets = await db.Set<PromotionConditionSelectionSet>().AsNoTracking()
            .Where(x => x.PromotionVersionId == versionId).ToArrayAsync(token);
        if (sets.GroupBy(x => x.NodeId).Any(g => g.Count() != 1)) throw ScopeRejected();
        var setByNode = sets.ToDictionary(x => x.NodeId);
        var setIds = sets.Select(x => x.SelectionSetId).ToArray();
        var members = setIds.Length == 0
            ? Array.Empty<PromotionConditionMember>()
            : await db.Set<PromotionConditionMember>().AsNoTracking()
                .Where(x => setIds.Contains(x.SelectionSetId)).ToArrayAsync(token);
        var membersBySet = members.GroupBy(x => x.SelectionSetId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<Guid>)g.Select(x => x.ReferenceId)
                .OrderBy(x => x.ToString("D"), StringComparer.Ordinal).ToArray());

        TargetLeaf ToLeaf(PromotionConditionNode node)
        {
            var fact = node.PredicateFact;
            var op = node.ComparisonOperator;
            if (fact is null || op is null) throw ScopeRejected();
            if (!setByNode.TryGetValue(node.NodeId, out var set)
                || !string.Equals(set.ReferenceKind, fact, StringComparison.Ordinal)
                || !membersBySet.TryGetValue(set.SelectionSetId, out var ids)
                || ids.Count == 0 || ids.Contains(Guid.Empty)
                || set.MemberCount != ids.Count || node.MemberCount != ids.Count
                || node.IncludeDescendants)
                throw ScopeRejected();
            if (fact == "offer_id")
            {
                if (op is not ("in" or "all_of")) throw ScopeRejected();
            }
            else if (fact is "product_id" or "variant_id" or "brand_id" or "category_id"
                or "seller_party_id")
            {
                if (op is not ("in" or "not_in" or "eq" or "neq")) throw ScopeRejected();
                if (op is ("eq" or "neq") && ids.Count != 1) throw ScopeRejected();
            }
            else
            {
                throw ScopeRejected();
            }
            return new TargetLeaf(fact, op, ids);
        }

        var leaves = versionNodes.Where(x => x.NodeKind == "predicate" && x.PredicateFamily == "target")
            .Select(x => new ScopedLeaf(x, ToLeaf(x))).ToArray();

        var groupOrder = new[]
        {
            "offer_id", "product_id", "variant_id", "brand_id", "category_id", "seller_party_id"
        };
        var groups = new List<CampaignParticipationScopeGroup>();
        foreach (var fact in groupOrder)
        {
            var ids = leaves.Where(x => x.Leaf.Fact == fact).SelectMany(x => x.Leaf.Ids).Distinct()
                .OrderBy(x => x.ToString("D"), StringComparer.Ordinal).ToArray();
            if (ids.Length > 0) groups.Add(new CampaignParticipationScopeGroup(fact, ids));
        }

        var usedFacts = leaves.Select(x => x.Leaf.Fact).Distinct().ToArray();
        if (usedFacts.Contains("offer_id"))
        {
            if (usedFacts.Length != 1) throw ScopeRejected();
            foreach (var leaf in leaves)
            {
                if (AncestorChain(leaf.Node, byId)
                    .Any(n => n.NodeKind != "group" || n.GroupOperator != "all")) throw ScopeRejected();
            }
            var intersected = leaves[0].Leaf.Ids.ToHashSet();
            foreach (var leaf in leaves.Skip(1)) intersected.IntersectWith(leaf.Leaf.Ids);
            if (intersected.Count == 0) throw ScopeRejected();
            var offerIds = intersected.OrderBy(x => x.ToString("D"), StringComparer.Ordinal).ToArray();
            var direct = new PromotionItemScopeDirect(offerIds, null, null, null, null, null);
            return new PersistedScope(new PromotionItemScopeSpec("direct", direct, null), groups, conditions);
        }
        if (usedFacts.Any(f => f is not ("product_id" or "variant_id" or "brand_id" or "category_id"
            or "seller_party_id")))
            throw ScopeRejected();

        PromotionItemScopeSelector? Build(Guid nodeId)
        {
            var node = byId[nodeId];
            if (node.NodeKind == "predicate")
            {
                if (node.PredicateFamily != "target") return null;
                var leaf = leaves.Single(x => x.Node.NodeId == nodeId).Leaf;
                var field = leaf.Fact switch
                {
                    "product_id" => "product",
                    "variant_id" => "variant",
                    "brand_id" => "brand",
                    "category_id" => "category",
                    "seller_party_id" => "seller",
                    _ => throw ScopeRejected(),
                };
                var leafOperator = leaf.Operator switch
                {
                    "in" => "any",
                    "not_in" => "none",
                    "eq" => "eq",
                    "neq" => "ne",
                    _ => throw ScopeRejected(),
                };
                return new PromotionItemScopeSelector("leaf", null, field, leafOperator,
                    leaf.Ids.Select(x => x.ToString("D")).ToArray(), null, null, null, null);
            }
            if (node.NodeKind != "group") throw ScopeRejected();
            var childIds = childrenByParent.TryGetValue(nodeId, out var childNodes)
                ? childNodes.Select(x => x.NodeId).ToArray() : Array.Empty<Guid>();
            if (node.GroupOperator == "not")
            {
                if (childIds.Length != 1) throw ScopeRejected();
                var inner = Build(childIds[0]);
                if (inner is null) return null;
                return new PromotionItemScopeSelector("group", "not", null, null, null, null, null, null,
                    new[] { inner });
            }
            if (node.GroupOperator is not ("all" or "any")) throw ScopeRejected();
            if (node.GroupOperator == "any" && childIds.Length == 0) throw ScopeRejected();
            var built = new List<PromotionItemScopeSelector>();
            foreach (var childId in childIds)
            {
                var child = Build(childId);
                if (child is null)
                {
                    if (node.GroupOperator == "any") throw ScopeRejected();
                    continue;
                }
                built.Add(child);
            }
            if (built.Count == 0) return null;
            if (built.Count == 1) return built[0];
            return new PromotionItemScopeSelector("group", node.GroupOperator, null, null, null, null, null,
                null, built);
        }
        var selector = Build(roots[0].NodeId);
        if (selector is null) throw ScopeRejected();
        return new PersistedScope(new PromotionItemScopeSpec("dynamic", null, selector), groups, conditions);
    }

    private static PersistedScope AllItemsScope() => new(
        new PromotionItemScopeSpec("all", null, null), Array.Empty<CampaignParticipationScopeGroup>(),
        new CampaignParticipationConditionSummary("all_items", null));

    private static CampaignParticipationConditionSummary BuildConditionSummary(
        PromotionConditionNode root,
        IReadOnlyDictionary<Guid, PromotionConditionNode[]> childrenByParent,
        bool excluding)
    {
        CampaignParticipationConditionNode BuildNode(PromotionConditionNode node, bool parentExcluding)
        {
            var childNodes = childrenByParent.TryGetValue(node.NodeId, out var childNodesStored)
                ? childNodesStored : Array.Empty<PromotionConditionNode>();
            if (node.NodeKind == "group")
            {
                var inherited = node.GroupOperator == "not" ? !parentExcluding : parentExcluding;
                var childViews = childNodes.Select(child => BuildNode(child, inherited)).ToArray();
                return new CampaignParticipationConditionNode("group", node.GroupOperator, parentExcluding,
                    null, false, childViews.Sum(child => child.MemberCount), childViews);
            }
            var excludes = parentExcluding || node.ComparisonOperator is "not_in" or "neq";
            return new CampaignParticipationConditionNode("predicate", node.ComparisonOperator, excludes,
                node.PredicateFact, node.IncludeDescendants, node.MemberCount,
                Array.Empty<CampaignParticipationConditionNode>());
        }
        return new CampaignParticipationConditionSummary("conditions", BuildNode(root, excluding));
    }

    private sealed record ScopedLeaf(PromotionConditionNode Node, TargetLeaf Leaf);

    private static IEnumerable<PromotionConditionNode> AncestorChain(PromotionConditionNode node,
        IReadOnlyDictionary<Guid, PromotionConditionNode> byId)
    {
        Guid? parent = node.ParentNodeId;
        while (parent is { } id)
        {
            if (!byId.TryGetValue(id, out var ancestor)) throw ScopeRejected();
            yield return ancestor;
            parent = ancestor.ParentNodeId;
        }
    }

    private static IEnumerable<Guid> GiftSuppliersOf(CampaignContractDocument document,
        ResolvedReferences references)
    {
        foreach (var benefit in document.Benefits ?? [])
        {
            foreach (var gift in benefit.GiftItems ?? []) yield return GiftSupplier(gift, references);
            foreach (var tier in benefit.Tiers ?? [])
                foreach (var gift in tier.Gifts ?? []) yield return GiftSupplier(gift, references);
        }
    }

    private static Guid GiftSupplier(GiftRowInput gift, ResolvedReferences references)
    {
        if (gift.RowKind == "offer" && gift.OfferId is { } offerId
            && references.OfferSuppliers.TryGetValue(offerId, out var offerSupplier))
            return offerSupplier;
        if (gift.RowKind == "bundle" && gift.BundleId is { } bundleId
            && gift.BundleRevision is { } bundleRevision
            && references.Bundles.TryGetValue(new BundleRevisionKey(bundleId, bundleRevision), out var bundle)
            && bundle.SellerPartyId != Guid.Empty)
            return bundle.SellerPartyId;
        throw ScopeRejected();
    }

    private static ContractOperationException ScopeRejected() =>
        new(PromotionErrorCodes.CampaignConfirmRejected);

    internal async Task ValidateExternalFactsAsync(CampaignContractDocument document, CancellationToken token)
    {
        var giftOfferIds = new HashSet<Guid>();
        var bundleKeys = new HashSet<BundleRevisionKey>();
        var requiredGiftQuantity = new Dictionary<Guid, decimal>();
        var requiredBundleQuantity = new Dictionary<BundleRevisionKey, decimal>();
        foreach (var b in document.Benefits ?? [])
        {
            foreach (var g in b.GiftItems ?? [])
                CollectGiftRow(g, giftOfferIds, bundleKeys, requiredGiftQuantity, requiredBundleQuantity);
            foreach (var t in b.Tiers ?? [])
                foreach (var g in t.Gifts ?? [])
                    CollectGiftRow(g, giftOfferIds, bundleKeys, requiredGiftQuantity, requiredBundleQuantity);
            if (b.Family == "set_price" && b.SetPriceVariant == "bundle" && b.BundleId is { } bundleId
                && b.BundleRevision is { } bundleRevision)
                bundleKeys.Add(new BundleRevisionKey(bundleId, bundleRevision));
        }
        foreach (var key in bundleKeys)
        {
            var definitions = await bundles.FindBundlesBatchAsync([key], token)
                ?? new Dictionary<BundleRevisionKey, BundleDefinitionReference>();
            if (!definitions.TryGetValue(key, out var definition) || definition is null || !definition.IsPublishable)
                Invalid();
            var availability = await bundles.GetBundleAvailabilityAsync(key.BundleId, key.BundleRevision, token);
            if (availability is null || !availability.Exists || !availability.Available
                || availability.MaximumCompleteBundleUnits < requiredBundleQuantity.GetValueOrDefault(key, 1m)) Invalid();
            if (requiredBundleQuantity.TryGetValue(key, out var units))
            {
                foreach (var component in definition.Components)
                {
                    giftOfferIds.Add(component.OfferId);
                    requiredGiftQuantity[component.OfferId] = requiredGiftQuantity.GetValueOrDefault(component.OfferId)
                        + units * component.Quantity;
                }
            }
        }
        if (giftOfferIds.Count > 0)
        {
            var facts = await giftEligibility.GetOfferGiftEligibilityBatchAsync(giftOfferIds.ToArray(), token)
                ?? new Dictionary<Guid, OfferGiftEligibilityFact>();
            foreach (var offerId in giftOfferIds)
            {
                if (!facts.TryGetValue(offerId, out var fact) || !fact.Exists || !fact.GiftCapable
                    || !fact.EligibleForGift)
                    Invalid();
                var availability = await giftEligibility.GetOfferGiftAvailabilityAsync(offerId, token);
                if (availability is null || !availability.Exists || !availability.GiftCapable
                    || !availability.Available
                    || availability.AvailableQuantity < requiredGiftQuantity.GetValueOrDefault(offerId))
                    Invalid();
            }
        }
    }

    private async Task<IReadOnlySet<Guid>> ResolveEligiblePartnersAsync(IReadOnlyCollection<Guid> partnerIds,
        CancellationToken token)
    {
        var eligible = new HashSet<Guid>();
        if (partnerIds.Count == 0) return eligible;
        var resolved = await partners.ResolveEligibleAsync(partnerIds, token)
            ?? new Dictionary<Guid, CommercialPartnerReference>();
        foreach (var partnerId in partnerIds)
        {
            if (resolved.TryGetValue(partnerId, out var reference) && reference.PartyId == partnerId
                && reference.IsEligible)
                eligible.Add(partnerId);
        }
        return eligible;
    }

    private async Task<CampaignContractDocument> ReadDocumentAsync(CampaignContractRevision revision,
        CancellationToken token, bool verifyFingerprint = false)
    {
        var revisionId = revision.RevisionId;
        var benefits = await db.Set<CampaignBenefit>().AsNoTracking().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.BenefitOrder).ToArrayAsync(token);
        var giftItems = await db.Set<CampaignBenefitGiftItem>().AsNoTracking().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.BenefitId).ThenBy(x => x.RowOrder).ToArrayAsync(token);
        var targetItems = await db.Set<CampaignBenefitSetPriceTarget>().AsNoTracking()
            .Where(x => x.RevisionId == revisionId).OrderBy(x => x.BenefitId).ThenBy(x => x.TargetOrder)
            .ToArrayAsync(token);
        var comboItems = await db.Set<CampaignBenefitCombinationItem>().AsNoTracking()
            .Where(x => x.RevisionId == revisionId).OrderBy(x => x.BenefitId).ThenBy(x => x.ItemOrder)
            .ToArrayAsync(token);
        var shippingMethods = await db.Set<CampaignBenefitShippingMethod>().AsNoTracking()
            .Where(x => x.RevisionId == revisionId).OrderBy(x => x.BenefitId).ThenBy(x => x.MethodOrder)
            .ToArrayAsync(token);
        var tiers = await db.Set<CampaignBenefitTier>().AsNoTracking().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.BenefitId).ThenBy(x => x.TierOrder).ToArrayAsync(token);
        var tierComponents = await db.Set<CampaignBenefitTierComponent>().AsNoTracking()
            .Where(x => x.RevisionId == revisionId).OrderBy(x => x.TierId).ThenBy(x => x.ComponentOrder)
            .ToArrayAsync(token);
        var tierGifts = await db.Set<CampaignBenefitTierGift>().AsNoTracking().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.TierId).ThenBy(x => x.GiftOrder).ToArrayAsync(token);
        var plans = await db.Set<CampaignFundingPlan>().AsNoTracking().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.PlanId).ToArrayAsync(token);
        var allocations = await db.Set<CampaignFundingAllocation>().AsNoTracking()
            .Where(x => x.RevisionId == revisionId).OrderBy(x => x.PlanId).ThenBy(x => x.AllocationOrder)
            .ToArrayAsync(token);
        var valuations = await db.Set<CampaignGiftValuation>().AsNoTracking().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.BenefitId).ThenBy(x => x.ValuationId).ToArrayAsync(token);
        var limits = await db.Set<CampaignLimits>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.RevisionId == revisionId, token);
        var benefitCaps = await db.Set<CampaignBenefitCap>().AsNoTracking().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.BenefitId).ThenBy(x => x.Unit).ToArrayAsync(token);
        var tierCaps = await db.Set<CampaignTierCap>().AsNoTracking().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.TierId).ThenBy(x => x.CapId).ToArrayAsync(token);
        var funderLimits = await db.Set<CampaignFunderLimit>().AsNoTracking()
            .Where(x => x.RevisionId == revisionId).OrderBy(x => x.LimitId).ToArrayAsync(token);
        if (verifyFingerprint)
        {
            var scopeMaterial = await BuildScopeMaterialAsync(revision.CampaignId, token);
            var current = CampaignContractFingerprint.Compute(scopeMaterial, revision, benefits, giftItems,
                targetItems, comboItems, shippingMethods, tiers, tierComponents, tierGifts, plans, allocations,
                valuations, limits, benefitCaps, tierCaps, funderLimits);
            if (!string.Equals(current, revision.TermsFingerprint, StringComparison.Ordinal))
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        return BuildDocument(revision.Currency, revision.ParticipationDeadline, benefits, giftItems, targetItems,
            comboItems, shippingMethods, tiers, tierComponents, tierGifts, plans, allocations, valuations, limits,
            benefitCaps, tierCaps, funderLimits);
    }

    private async Task DeleteRevisionChildrenAsync(Guid revisionId, CancellationToken token)
    {
        await DeleteRowsAsync(db.Set<CampaignGiftValuation>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignTierCap>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignBenefitTierComponent>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignBenefitTierGift>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignBenefitTier>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignBenefitCap>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignBenefitGiftItem>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignBenefitSetPriceTarget>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignBenefitCombinationItem>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignBenefitShippingMethod>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignFundingAllocation>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignFundingPlan>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignFunderLimit>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignLimits>().Where(x => x.RevisionId == revisionId), token);
        await DeleteRowsAsync(db.Set<CampaignBenefit>().Where(x => x.RevisionId == revisionId), token);
    }

    private async Task DeleteRowsAsync<TEntity>(IQueryable<TEntity> query, CancellationToken token)
        where TEntity : class
    {
        var rows = await query.ToListAsync(token);
        if (rows.Count == 0) return;
        db.Set<TEntity>().RemoveRange(rows);
        await db.SaveChangesAsync(token);
    }

    private async Task<string> BuildScopeMaterialAsync(Guid campaignId, CancellationToken token)
    {
        var tree = await db.Set<CampaignCustomerTargetTree>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId, token);
        var customerSets = await db.Set<CampaignCustomerSelectionSet>().AsNoTracking()
            .Where(x => x.CampaignId == campaignId)
            .OrderBy(x => x.Side).ThenBy(x => x.CriterionId).ThenBy(x => x.SelectionSetId)
            .ToArrayAsync(token);
        var rules = await db.Promotions.AsNoTracking()
            .Where(x => x.CampaignId == campaignId && x.RuleSchemaVersion == 1)
            .OrderBy(x => x.PromotionId).ToArrayAsync(token);
        var ruleIds = rules.Select(x => x.PromotionId).ToArray();
        var versions = await db.Set<PromotionVersion>().AsNoTracking()
            .Where(x => ruleIds.Contains(x.PromotionId))
            .OrderBy(x => x.PromotionId).ThenBy(x => x.VersionNumber).ThenBy(x => x.PromotionVersionId)
            .ToArrayAsync(token);
        var versionIds = versions.Select(x => x.PromotionVersionId).ToArray();
        var nodes = await db.Set<PromotionConditionNode>().AsNoTracking()
            .Where(x => versionIds.Contains(x.PromotionVersionId))
            .OrderBy(x => x.PromotionVersionId).ThenBy(x => x.Depth).ThenBy(x => x.SortOrder).ThenBy(x => x.NodeId)
            .ToArrayAsync(token);
        var conditionSets = await db.Set<PromotionConditionSelectionSet>().AsNoTracking()
            .Where(x => versionIds.Contains(x.PromotionVersionId))
            .OrderBy(x => x.PromotionVersionId).ThenBy(x => x.NodeId).ThenBy(x => x.SelectionSetId)
            .ToArrayAsync(token);

        var b = new StringBuilder();
        b.Append("tree|").Append(tree?.DefinitionJson ?? "-").Append('\n');
        foreach (var s in customerSets)
            b.Append("cs|").Append(s.Side).Append('|').Append(Id(s.CriterionId)).Append('|')
                .Append(Id(s.SelectionSetId)).Append('|').Append(Long(s.Revision)).Append('|')
                .Append(Int(s.MemberCount)).Append('\n');
        foreach (var r in rules)
            b.Append("rule|").Append(Id(r.PromotionId)).Append('|').Append(r.Name).Append('|')
                .Append(r.Status).Append('|').Append(Short(r.RuleSchemaVersion)).Append('|')
                .Append(Int(r.Priority)).Append('|').Append(Ticks(r.EffectiveFrom)).Append('|')
                .Append(Ticks(r.EffectiveTo)).Append('|').Append(r.StackingPolicy).Append('|')
                .Append(r.DiscountKind).Append('|').Append(Dec(r.PercentageRate)).Append('|')
                .Append(Dec(r.FixedAmount)).Append('|').Append(r.FixedAmountCurrency ?? "-").Append('|')
                .Append(r.CouponCode ?? "-").Append('|').Append(Id(r.OfferId)).Append('|')
                .Append(Id(r.CatalogVariantId)).Append('|').Append(Id(r.CategoryId)).Append('|')
                .Append(Id(r.SellerPartyId)).Append('|').Append(r.Market ?? "-").Append('|')
                .Append(r.SalesChannel ?? "-").Append('|').Append(r.Currency ?? "-").Append('|')
                .Append(Id(r.CustomerPartyId)).Append('|').Append(Id(r.OrganizationPartyId)).Append('|')
                .Append(Int(r.MinimumQuantity)).Append('|').Append(Dec(r.MinimumSubtotal)).Append('\n');
        foreach (var v in versions)
            b.Append("rv|").Append(Id(v.PromotionVersionId)).Append('|').Append(Id(v.PromotionId)).Append('|')
                .Append(Int(v.VersionNumber)).Append('|').Append(v.State).Append('|').Append(Long(v.Revision))
                .Append('\n');
        foreach (var n in nodes)
            b.Append("rn|").Append(Id(n.NodeId)).Append('|').Append(Id(n.PromotionVersionId)).Append('|')
                .Append(Id(n.ParentNodeId)).Append('|').Append(Short(n.ParentDepth)).Append('|')
                .Append(Short(n.Depth)).Append('|').Append(Int(n.SortOrder)).Append('|').Append(n.NodeKind)
                .Append('|').Append(n.GroupOperator ?? "-").Append('|').Append(n.PredicateFamily ?? "-")
                .Append('|').Append(n.PredicateFact ?? "-").Append('|').Append(n.ComparisonOperator ?? "-")
                .Append('|').Append(n.IncludeDescendants ? "1" : "0").Append('|').Append(Int(n.MemberCount))
                .Append('|').Append(Id(n.ScopeSellerId)).Append('|').Append(Dec(n.ValueAmount)).Append('|')
                .Append(Dec(n.ValueAmountUpper)).Append('|').Append(n.ValueCurrency ?? "-").Append('|')
                .Append(n.ValueUnit ?? "-").Append('|').Append(n.HistoryWindow ?? "-").Append('|')
                .Append(Int(n.ValueWindowDays)).Append('|').Append(Date(n.ValueDateFrom)).Append('|')
                .Append(Date(n.ValueDateTo)).Append('|').Append(Time(n.ValueTimeFrom)).Append('|')
                .Append(Time(n.ValueTimeTo)).Append('|')
                .Append(n.ReferenceCodes is null
                    ? "-"
                    : string.Join(",", n.ReferenceCodes.OrderBy(x => x, StringComparer.Ordinal)))
                .Append('|').Append(n.ReferenceKind ?? "-").Append('|')
                .Append(n.PaymentMethodIds is null
                    ? "-"
                    : string.Join(",", n.PaymentMethodIds.Select(x => x.ToString("D"))
                        .OrderBy(x => x, StringComparer.Ordinal)))
                .Append('\n');
        foreach (var s in conditionSets)
            b.Append("rs|").Append(Id(s.SelectionSetId)).Append('|').Append(Id(s.PromotionVersionId)).Append('|')
                .Append(Id(s.NodeId)).Append('|').Append(s.ReferenceKind).Append('|').Append(Int(s.MemberCount))
                .Append('|').Append(Long(s.Revision)).Append('\n');
        return b.ToString();
    }

    private static void EnsureGlobalIdentifiers(CampaignContractDocument document)
    {
        var seen = new HashSet<Guid>();
        void Take(Guid id)
        {
            if (id == Guid.Empty || !seen.Add(id)) Invalid();
        }
        foreach (var b in document.Benefits)
        {
            Take(b.BenefitId);
            foreach (var g in b.GiftItems) Take(g.RowId);
            foreach (var t in b.SetPriceTargets) Take(t.TargetId);
            foreach (var c in b.CombinationItems) Take(c.CombinationItemId);
            foreach (var tier in b.Tiers)
            {
                Take(tier.TierId);
                foreach (var c in tier.Components) Take(c.ComponentId);
                foreach (var g in tier.Gifts) Take(g.RowId);
                foreach (var cap in tier.Caps) Take(cap.CapId);
            }
            foreach (var v in b.GiftValuations) Take(v.ValuationId);
        }
        foreach (var p in document.FundingPlans)
        {
            Take(p.PlanId);
            foreach (var a in p.Allocations) Take(a.AllocationId);
        }
        if (document.Limits is { } limits)
            foreach (var f in limits.FunderLimits) Take(f.LimitId);
    }

    private static CampaignContractDocument NormalizeDocument(CampaignContractDocument document)
    {
        var currency = (document.Currency ?? "").Trim().ToUpperInvariant();
        var deadline = document.ParticipationDeadline is { } d ? Canonical(d) : (DateTimeOffset?)null;
        var benefits = new List<BenefitInput>();
        foreach (var raw in document.Benefits ?? [])
        {
            if (raw is null) Invalid();
            var gifts = new List<GiftRowInput>();
            foreach (var g in raw.GiftItems ?? [])
            {
                if (g is null) Invalid();
                gifts.Add(g);
            }
            var targets = new List<SetPriceTargetInput>();
            foreach (var t in raw.SetPriceTargets ?? [])
            {
                if (t is null) Invalid();
                targets.Add(t with { Currency = (t.Currency ?? "").Trim().ToUpperInvariant() });
            }
            var combos = new List<CombinationItemInput>();
            foreach (var c in raw.CombinationItems ?? [])
            {
                if (c is null) Invalid();
                combos.Add(c);
            }
            var shipping = new List<string>();
            foreach (var s in raw.ShippingMethods ?? [])
                shipping.Add(s is null ? "" : s.Trim());
            var tiers = new List<TierInput>();
            foreach (var tier in raw.Tiers ?? [])
            {
                if (tier is null) Invalid();
                var components = new List<TierComponentInput>();
                foreach (var c in tier.Components ?? [])
                {
                    if (c is null) Invalid();
                    components.Add(c);
                }
                var tierGifts = new List<GiftRowInput>();
                foreach (var g in tier.Gifts ?? [])
                {
                    if (g is null) Invalid();
                    tierGifts.Add(g);
                }
                var tierCaps = new List<TierCapInput>();
                foreach (var cap in tier.Caps ?? [])
                {
                    if (cap is null) Invalid();
                    tierCaps.Add(cap);
                }
                tiers.Add(tier with { Components = components, Gifts = tierGifts, Caps = tierCaps });
            }
            var caps = new List<BenefitCapInput>();
            foreach (var c in raw.Caps ?? [])
            {
                if (c is null) Invalid();
                caps.Add(c);
            }
            var valuations = new List<GiftValuationInput>();
            foreach (var v in raw.GiftValuations ?? [])
            {
                if (v is null) Invalid();
                valuations.Add(v with
                {
                    Currency = v.Currency is null ? null : v.Currency.Trim().ToUpperInvariant(),
                    AgreementRef = NormalizeAgreement(v.AgreementRef),
                    ApprovedAt = v.ApprovedAt is { } approvedAt ? Canonical(approvedAt) : null,
                });
            }
            benefits.Add(raw with
            {
                GiftItems = gifts, SetPriceTargets = targets, CombinationItems = combos,
                ShippingMethods = shipping, Tiers = tiers, Caps = caps, GiftValuations = valuations,
            });
        }
        var plans = new List<FundingPlanInput>();
        foreach (var p in document.FundingPlans ?? [])
        {
            if (p is null) Invalid();
            var allocations = new List<FundingAllocationInput>();
            foreach (var a in p.Allocations ?? [])
            {
                if (a is null) Invalid();
                allocations.Add(a);
            }
            plans.Add(p with { Allocations = allocations });
        }
        LimitsInput? limits = null;
        if (document.Limits is { } rawLimits)
        {
            var funders = new List<FunderLimitInput>();
            foreach (var f in rawLimits.FunderLimits ?? [])
            {
                if (f is null) Invalid();
                funders.Add(f);
            }
            limits = rawLimits with { FunderLimits = funders };
        }
        return document with
        {
            Currency = currency, ParticipationDeadline = deadline, Benefits = benefits,
            FundingPlans = plans, Limits = limits,
        };
    }

    private static CampaignContractDocument BuildDocument(string currency,
        DateTimeOffset? participationDeadline, CampaignBenefit[] benefits, CampaignBenefitGiftItem[] giftItems,
        CampaignBenefitSetPriceTarget[] targetItems, CampaignBenefitCombinationItem[] comboItems,
        CampaignBenefitShippingMethod[] shippingMethods, CampaignBenefitTier[] tiers,
        CampaignBenefitTierComponent[] tierComponents, CampaignBenefitTierGift[] tierGifts,
        CampaignFundingPlan[] plans, CampaignFundingAllocation[] allocations,
        CampaignGiftValuation[] valuations, CampaignLimits? limits, CampaignBenefitCap[] benefitCaps,
        CampaignTierCap[] tierCaps, CampaignFunderLimit[] funderLimits)
    {
        var benefitRows = new List<BenefitInput>();
        foreach (var b in benefits)
        {
            var bGifts = giftItems.Where(x => x.BenefitId == b.BenefitId).OrderBy(x => x.RowOrder)
                .Select(x => new GiftRowInput(x.GiftItemId, x.RowKind, x.OfferId, x.BundleId, x.BundleRevision,
                    x.Quantity)).ToArray();
            var bTargets = targetItems.Where(x => x.BenefitId == b.BenefitId).OrderBy(x => x.TargetOrder)
                .Select(x => new SetPriceTargetInput(x.TargetId, x.OfferId, x.SpecialPriceMinor, x.Currency))
                .ToArray();
            var bCombos = comboItems.Where(x => x.BenefitId == b.BenefitId).OrderBy(x => x.ItemOrder)
                .Select(x => new CombinationItemInput(x.CombinationItemId, x.ProductId, x.RequiredQuantity))
                .ToArray();
            var bShipping = shippingMethods.Where(x => x.BenefitId == b.BenefitId).OrderBy(x => x.MethodOrder)
                .Select(x => x.MethodCode).ToArray();
            var bTiers = new List<TierInput>();
            foreach (var tier in tiers.Where(x => x.BenefitId == b.BenefitId).OrderBy(x => x.TierOrder))
            {
                var tComponents = tierComponents.Where(x => x.TierId == tier.TierId)
                    .OrderBy(x => x.ComponentOrder)
                    .Select(x => new TierComponentInput(x.ComponentId, x.ComponentKind, x.PercentageBps,
                        x.AmountMinor)).ToArray();
                var tGifts = tierGifts.Where(x => x.TierId == tier.TierId).OrderBy(x => x.GiftOrder)
                    .Select(x => new GiftRowInput(x.TierGiftId, x.RowKind, x.OfferId, x.BundleId,
                        x.BundleRevision, x.Quantity)).ToArray();
                var tCaps = tierCaps.Where(x => x.TierId == tier.TierId)
                    .OrderBy(x => x.TargetKind, StringComparer.Ordinal).ThenBy(x => x.CapId.ToString("D"),
                        StringComparer.Ordinal)
                    .Select(x => new TierCapInput(x.CapId, x.TargetKind, x.ComponentId, x.TierGiftId, x.Unit,
                        x.CapAmount)).ToArray();
                bTiers.Add(new TierInput(tier.TierId, tier.Basis, tier.QuantityFrom, tier.QuantityTo,
                    tier.SpendFromMinor, tier.SpendToMinor, tComponents, tGifts, tCaps));
            }
            var bCaps = benefitCaps.Where(x => x.BenefitId == b.BenefitId)
                .OrderBy(x => x.Unit, StringComparer.Ordinal)
                .Select(x => new BenefitCapInput(x.BenefitId, x.Unit, x.CapAmount)).ToArray();
            var bValuations = valuations.Where(x => x.BenefitId == b.BenefitId)
                .OrderBy(x => x.ValuationId.ToString("D"), StringComparer.Ordinal)
                .Select(x => new GiftValuationInput(x.ValuationId, x.BenefitId, x.GiftItemId, x.TierGiftId,
                    x.Status, x.Authority, x.AuthorityPartyId, x.ValuationBasis, x.AmountMinor, x.Currency,
                    x.ValidityDays, x.AgreementRef, x.ApprovedAt, x.ApprovedByPartyId)).ToArray();
            benefitRows.Add(new BenefitInput(b.BenefitId, b.Form, b.Family, b.TierBasis, b.TierMode,
                b.QuantityPrecision, b.ReceiptMode, b.RepeatStep, b.RepeatCap, b.PercentageBps, b.AmountMinor,
                b.FixedMode, b.SetPriceVariant, b.BundleId, b.BundleRevision, b.BundleCompositionMode,
                b.ChooseNCount, b.BundlePriceMinor, b.ChooseCount, b.ShippingDiscountKind,
                b.ShippingMethodScope, b.ShippingPercentageBps, b.ShippingAmountMinor, b.CreditVersion,
                b.CreditKind, b.CreditPercentageBps, b.CreditAmountMinor, b.CreditExpiryKind,
                b.CreditExpiryDays, b.LoyaltyVersion, b.LoyaltyAwardMode, b.LoyaltyFixedPoints,
                b.LoyaltyIncrementMinor, b.LoyaltyPointsPerIncrement, bGifts, bTargets, bCombos, bShipping,
                bTiers, bCaps, bValuations));
        }
        var planRows = new List<FundingPlanInput>();
        foreach (var plan in plans.OrderBy(x => x.PlanScope == "campaign_default" ? 0 : 1)
                     .ThenBy(x => x.PlanId.ToString("D"), StringComparer.Ordinal))
        {
            var planAllocations = allocations.Where(x => x.PlanId == plan.PlanId)
                .OrderBy(x => x.AllocationOrder)
                .Select(x => new FundingAllocationInput(x.AllocationId, x.PartyType, x.PartyId, x.ShareBps))
                .ToArray();
            planRows.Add(new FundingPlanInput(plan.PlanId, plan.PlanScope, plan.BenefitId, plan.Mode,
                planAllocations));
        }
        LimitsInput? limitsInput = null;
        if (limits is not null)
        {
            var funderRows = funderLimits
                .OrderBy(x => x.FunderKind, StringComparer.Ordinal)
                .ThenBy(x => x.LimitId.ToString("D"), StringComparer.Ordinal)
                .Select(x => new FunderLimitInput(x.LimitId, x.FunderKind, x.PartyId, x.CapMinor)).ToArray();
            limitsInput = new LimitsInput(limits.BudgetMode, limits.BudgetCapMinor, limits.MaxCampaignOrders,
                limits.MaxUsesPerCustomer, limits.PerCustomerPeriod, limits.MaxMonetaryPerOrderMinor,
                limits.ClaimPolicy, limits.CouponCode, funderRows);
        }
        return new CampaignContractDocument(currency, participationDeadline, benefitRows, planRows, limitsInput);
    }


    // A null seller is also used by SingleStore. Unknown edition is intentionally fail-closed.
    private bool RequiresSellerParticipation(CommercialCampaign campaign) =>
        campaign.SellerPartyId is null && edition?.Current?.Edition != ToobaEdition.SingleStore;

    private CampaignContractSnapshot ToSnapshot(CommercialCampaign campaign,
        CampaignContractRevision? revision, CampaignContractDocument? document)
    {
        if (revision is null)
        {
            return new CampaignContractSnapshot(campaign.CampaignId, campaign.SellerPartyId, campaign.Name,
                campaign.EffectiveFrom, campaign.EffectiveTo, campaign.Revision, null, 0, 0,
                CampaignContractLifecycles.Draft, campaign.Market, null, null, null, null, null, null, null,
                null, null, null, null, Array.Empty<string>(), Array.Empty<string>());
        }
        var publish = new SortedSet<string>(document is null
            ? Array.Empty<string>() : CampaignContractRules.PublishBlockers(document), StringComparer.Ordinal);
        var activation = new SortedSet<string>(document is null
            ? Array.Empty<string>() : CampaignContractRules.ActivationBlockers(document), StringComparer.Ordinal);
        if (RequiresSellerParticipation(campaign))
        {
            publish.Add("GATE-PARTICIPATION-LIFECYCLE-EDGES");
            activation.Add("GATE-PARTICIPATION-LIFECYCLE-EDGES");
        }
        return new CampaignContractSnapshot(campaign.CampaignId, campaign.SellerPartyId, revision.Name,
            revision.EffectiveFrom, revision.EffectiveTo, campaign.Revision, revision.RevisionId,
            revision.RevisionNumber, revision.ContractVersion, revision.Lifecycle, revision.Market,
            revision.Currency, revision.ParticipationDeadline, revision.TermsFingerprint, revision.CreatedAt,
            revision.ConfirmedAt, revision.PublishedAt, revision.ActivatedAt, revision.EndedAt,
            revision.WithdrawnAt, revision.SupersededAt, document, publish.ToArray(), activation.ToArray());
    }

    private static bool HasValuationApprovalClaim(GiftValuationInput value) =>
        value.Status == "valued" || value.ApprovedAt is not null || value.ApprovedByPartyId is not null
        || value.AmountMinor is not null || value.Currency is not null || value.AuthorityPartyId is not null
        || value.Authority is not null || value.ValuationBasis is not null || value.ValidityDays is not null
        || !string.IsNullOrWhiteSpace(value.AgreementRef);

    private static string NormalizeCurrency(string? value) =>
        (value ?? "").Trim().ToUpperInvariant();

    private static string? NormalizeAgreement(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static GiftValuationInput PendingValuation(GiftValuationInput value) =>
        new(value.ValuationId, value.BenefitId, value.GiftItemId, value.TierGiftId, "pending_supplier",
            null, null, null, null, null, null, null, null, null);

    private static bool SameValuationEcho(GiftValuationInput value, GiftValuationInput prior) =>
        value.ValuationId == prior.ValuationId && value.BenefitId == prior.BenefitId
        && value.GiftItemId == prior.GiftItemId && value.TierGiftId == prior.TierGiftId
        && value.Status == prior.Status && value.Authority == prior.Authority
        && value.AuthorityPartyId == prior.AuthorityPartyId && value.ValuationBasis == prior.ValuationBasis
        && value.AmountMinor == prior.AmountMinor
        && NormalizeCurrency(value.Currency) == NormalizeCurrency(prior.Currency)
        && value.ValidityDays == prior.ValidityDays
        && NormalizeAgreement(value.AgreementRef) == NormalizeAgreement(prior.AgreementRef)
        && SameApprovedAt(value.ApprovedAt, prior.ApprovedAt)
        && value.ApprovedByPartyId == prior.ApprovedByPartyId;

    private static bool SameApprovedAt(DateTimeOffset? left, DateTimeOffset? right) =>
        left is { } l && right is { } r ? Canonical(l) == Canonical(r) : left is null && right is null;

    private static CampaignContractDocument ReconcileValuationEchoes(CampaignContractRevision? latest,
        CampaignContractDocument normalized, CampaignContractDocument? previousDocument, DateTimeOffset now)
    {
        var previous = new Dictionary<(Guid BenefitId, Guid ValuationId), GiftValuationInput>();
        if (previousDocument is not null)
            foreach (var priorBenefit in previousDocument.Benefits)
                foreach (var priorValue in priorBenefit.GiftValuations)
                    previous[(priorBenefit.BenefitId, priorValue.ValuationId)] = priorValue;

        var benefits = new List<BenefitInput>();
        foreach (var benefit in normalized.Benefits)
        {
            if (!benefit.GiftValuations.Any(HasValuationApprovalClaim))
            {
                benefits.Add(benefit);
                continue;
            }
            var valuations = new List<GiftValuationInput>();
            foreach (var value in benefit.GiftValuations)
            {
                if (!HasValuationApprovalClaim(value))
                {
                    valuations.Add(value);
                    continue;
                }
                if (!previous.TryGetValue((benefit.BenefitId, value.ValuationId), out var prior)
                    || !SameValuationEcho(value, prior) || prior.Status != "valued")
                    Invalid();
                if (latest is not { IsDraft: true })
                {
                    valuations.Add(PendingValuation(value));
                    continue;
                }
                var target = FindValuationTarget(normalized, value);
                var priorTarget = previousDocument is null ? null : FindValuationTarget(previousDocument, prior);
                var stillValid = target is not null && priorTarget is not null
                    && ApprovalStillValid(value, normalized, target.Value, priorTarget.Value,
                        previousDocument!, now);
                valuations.Add(stillValid ? value : PendingValuation(value));
            }
            benefits.Add(benefit with { GiftValuations = valuations });
        }
        return normalized with { Benefits = benefits };
    }

    private static bool ApprovalStillValid(GiftValuationInput value, CampaignContractDocument document,
        ValuationTarget target, ValuationTarget priorTarget, CampaignContractDocument previousDocument,
        DateTimeOffset now)
    {
        if (!SameGiftRow(target.Row, priorTarget.Row)) return false;
        if (target.Benefit.BenefitId != priorTarget.Benefit.BenefitId) return false;
        if (!string.Equals(BenefitMaterialCanon(target.Benefit), BenefitMaterialCanon(priorTarget.Benefit),
                StringComparison.Ordinal))
            return false;
        if ((target.Tier is null) != (priorTarget.Tier is null)) return false;
        if (target.Tier is not null && priorTarget.Tier is not null
            && target.Tier.TierId != priorTarget.Tier.TierId) return false;
        var newPlan = EffectivePlan(document, target.Benefit.BenefitId);
        var oldPlan = EffectivePlan(previousDocument, priorTarget.Benefit.BenefitId);
        if (newPlan is null || oldPlan is null
            || !string.Equals(PlanCanon(newPlan), PlanCanon(oldPlan), StringComparison.Ordinal))
            return false;
        var expectedAuthority = CampaignContractRules.ExpectedGiftValuationAuthority(newPlan.Allocations ?? []);
        if (!string.Equals(value.Authority, expectedAuthority, StringComparison.Ordinal)) return false;
        if (!string.Equals(NormalizeCurrency(value.Currency), NormalizeCurrency(document.Currency),
                StringComparison.Ordinal))
            return false;
        if (value.AmountMinor is null or <= 0 || value.ApprovedAt is not { } approvedAt) return false;
        var canonicalApproved = Canonical(approvedAt);
        if (canonicalApproved > now) return false;
        if (value.ValidityDays is { } days && now >= canonicalApproved.AddDays(days)) return false;
        return true;
    }

    private static CampaignContractDocument InvalidateStaleValuations(CampaignContractDocument document,
        ResolvedReferences references, IReadOnlyDictionary<Guid, Guid>? previousGiftSuppliers)
    {
        var benefits = new List<BenefitInput>();
        foreach (var benefit in document.Benefits)
        {
            if (!benefit.GiftValuations.Any(x => x.Status == "valued"))
            {
                benefits.Add(benefit);
                continue;
            }
            var valuations = new List<GiftValuationInput>();
            foreach (var value in benefit.GiftValuations)
            {
                if (value.Status != "valued")
                {
                    valuations.Add(value);
                    continue;
                }
                var target = FindValuationTarget(document, value);
                var supplier = target is { } found ? TryResolveGiftSupplier(found.Row, references) : null;
                var valid = supplier is { } resolved && resolved != Guid.Empty && value.Authority switch
                {
                    "supplier" => value.AuthorityPartyId == resolved,
                    "marketplace" => value.AuthorityPartyId is not null && value.ApprovedByPartyId is not null,
                    _ => false,
                };
                if (valid && value.GiftItemId is { } giftItemId)
                    valid = previousGiftSuppliers is not null
                        && previousGiftSuppliers.TryGetValue(giftItemId, out var storedSupplier)
                        && storedSupplier == supplier;
                valuations.Add(valid ? value : PendingValuation(value));
            }
            benefits.Add(benefit with { GiftValuations = valuations });
        }
        return document with { Benefits = benefits };
    }

    private static ValuationTarget? FindValuationTarget(CampaignContractDocument document,
        GiftValuationInput value)
    {
        var owner = document.Benefits.SingleOrDefault(x => x.BenefitId == value.BenefitId);
        if (owner is null) return null;
        if (value.GiftItemId is { } giftItemId)
        {
            var row = owner.GiftItems.SingleOrDefault(x => x.RowId == giftItemId);
            return row is null ? null : new ValuationTarget(owner, row, null);
        }
        if (value.TierGiftId is { } tierGiftId)
        {
            foreach (var tier in owner.Tiers)
            {
                var row = tier.Gifts.SingleOrDefault(x => x.RowId == tierGiftId);
                if (row is not null) return new ValuationTarget(owner, row, tier);
            }
        }
        return null;
    }

    private static Guid? TryResolveGiftSupplier(GiftRowInput row, ResolvedReferences references)
    {
        if (row.RowKind == "offer" && row.OfferId is { } offerId
            && references.OfferSuppliers.TryGetValue(offerId, out var offerSupplier)
            && offerSupplier != Guid.Empty)
            return offerSupplier;
        if (row.RowKind == "bundle" && row.BundleId is { } bundleId
            && row.BundleRevision is { } bundleRevision
            && references.Bundles.TryGetValue(new BundleRevisionKey(bundleId, bundleRevision), out var bundle)
            && bundle.SellerPartyId != Guid.Empty)
            return bundle.SellerPartyId;
        return null;
    }

    private static bool SameGiftRow(GiftRowInput left, GiftRowInput right) =>
        left.RowId == right.RowId && left.RowKind == right.RowKind && left.OfferId == right.OfferId
        && left.BundleId == right.BundleId && left.BundleRevision == right.BundleRevision
        && left.Quantity == right.Quantity;

    private static FundingPlanInput? EffectivePlan(CampaignContractDocument document, Guid benefitId) =>
        document.FundingPlans.FirstOrDefault(x => x.PlanScope == "benefit_override" && x.BenefitId == benefitId)
        ?? document.FundingPlans.FirstOrDefault(x => x.PlanScope == "campaign_default");

    private static string PlanCanon(FundingPlanInput plan)
    {
        var b = new StringBuilder();
        Field(b, plan.PlanId); Field(b, plan.PlanScope); Field(b, plan.BenefitId); Field(b, plan.Mode);
        foreach (var allocation in plan.Allocations.OrderBy(x => x.AllocationId))
        {
            Field(b, allocation.AllocationId); Field(b, allocation.PartyType); Field(b, allocation.PartyId);
            Field(b, allocation.ShareBps); b.Append(';');
        }
        return b.ToString();
    }

    private static string BenefitMaterialCanon(BenefitInput benefit)
    {
        var b = new StringBuilder();
        Field(b, benefit.BenefitId); Field(b, benefit.Form); Field(b, benefit.Family); Field(b, benefit.TierBasis);
        Field(b, benefit.TierMode); Field(b, benefit.QuantityPrecision); Field(b, benefit.ReceiptMode);
        Field(b, benefit.RepeatStep); Field(b, benefit.RepeatCap); Field(b, benefit.PercentageBps);
        Field(b, benefit.AmountMinor); Field(b, benefit.FixedMode); Field(b, benefit.SetPriceVariant);
        Field(b, benefit.BundleId); Field(b, benefit.BundleRevision); Field(b, benefit.BundleCompositionMode);
        Field(b, benefit.ChooseNCount); Field(b, benefit.BundlePriceMinor); Field(b, benefit.ChooseCount);
        Field(b, benefit.ShippingDiscountKind); Field(b, benefit.ShippingMethodScope);
        Field(b, benefit.ShippingPercentageBps); Field(b, benefit.ShippingAmountMinor);
        Field(b, benefit.CreditVersion); Field(b, benefit.CreditKind); Field(b, benefit.CreditPercentageBps);
        Field(b, benefit.CreditAmountMinor); Field(b, benefit.CreditExpiryKind); Field(b, benefit.CreditExpiryDays);
        Field(b, benefit.LoyaltyVersion); Field(b, benefit.LoyaltyAwardMode); Field(b, benefit.LoyaltyFixedPoints);
        Field(b, benefit.LoyaltyIncrementMinor); Field(b, benefit.LoyaltyPointsPerIncrement);
        b.Append('\n');
        foreach (var gift in benefit.GiftItems)
        {
            Field(b, gift.RowId); Field(b, gift.RowKind); Field(b, gift.OfferId); Field(b, gift.BundleId);
            Field(b, gift.BundleRevision); Field(b, gift.Quantity); b.Append(';');
        }
        b.Append('\n');
        foreach (var target in benefit.SetPriceTargets)
        {
            Field(b, target.TargetId); Field(b, target.OfferId); Field(b, target.SpecialPriceMinor);
            Field(b, target.Currency); b.Append(';');
        }
        b.Append('\n');
        foreach (var combo in benefit.CombinationItems)
        {
            Field(b, combo.CombinationItemId); Field(b, combo.ProductId); Field(b, combo.RequiredQuantity);
            b.Append(';');
        }
        b.Append('\n');
        foreach (var method in benefit.ShippingMethods) Field(b, method);
        b.Append('\n');
        foreach (var tier in benefit.Tiers) b.Append(TierCanon(tier)).Append('\n');
        foreach (var cap in benefit.Caps)
        {
            Field(b, cap.BenefitId); Field(b, cap.Unit); Field(b, cap.CapAmount); b.Append(';');
        }
        return b.ToString();
    }

    private static string TierCanon(TierInput tier)
    {
        var b = new StringBuilder();
        Field(b, tier.TierId); Field(b, tier.Basis); Field(b, tier.QuantityFrom); Field(b, tier.QuantityTo);
        Field(b, tier.SpendFromMinor); Field(b, tier.SpendToMinor); b.Append(';');
        foreach (var component in tier.Components)
        {
            Field(b, component.ComponentId); Field(b, component.ComponentKind); Field(b, component.PercentageBps);
            Field(b, component.AmountMinor); b.Append(';');
        }
        b.Append('|');
        foreach (var gift in tier.Gifts)
        {
            Field(b, gift.RowId); Field(b, gift.RowKind); Field(b, gift.OfferId); Field(b, gift.BundleId);
            Field(b, gift.BundleRevision); Field(b, gift.Quantity); b.Append(';');
        }
        b.Append('|');
        foreach (var cap in tier.Caps)
        {
            Field(b, cap.CapId); Field(b, cap.TargetKind); Field(b, cap.ComponentId); Field(b, cap.TierGiftId);
            Field(b, cap.Unit); Field(b, cap.CapAmount); b.Append(';');
        }
        return b.ToString();
    }

    private static void Field(StringBuilder b, object? value)
    {
        var text = value switch
        {
            null => "-",
            DateTimeOffset moment => moment.UtcTicks.ToString(CultureInfo.InvariantCulture),
            decimal number => number.ToString(CultureInfo.InvariantCulture),
            long number => number.ToString(CultureInfo.InvariantCulture),
            int number => number.ToString(CultureInfo.InvariantCulture),
            Guid id => id.ToString("D"),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "-",
        };
        b.Append(text).Append('|');
    }

    private async Task<RevisionChildRows> LoadRevisionChildrenTrackedAsync(Guid revisionId, CancellationToken token)
    {
        var benefits = await db.Set<CampaignBenefit>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.BenefitOrder).ToArrayAsync(token);
        var giftItems = await db.Set<CampaignBenefitGiftItem>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.BenefitId).ThenBy(x => x.RowOrder).ToArrayAsync(token);
        var targets = await db.Set<CampaignBenefitSetPriceTarget>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.BenefitId).ThenBy(x => x.TargetOrder).ToArrayAsync(token);
        var combos = await db.Set<CampaignBenefitCombinationItem>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.BenefitId).ThenBy(x => x.ItemOrder).ToArrayAsync(token);
        var shipping = await db.Set<CampaignBenefitShippingMethod>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.BenefitId).ThenBy(x => x.MethodOrder).ToArrayAsync(token);
        var tiers = await db.Set<CampaignBenefitTier>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.BenefitId).ThenBy(x => x.TierOrder).ToArrayAsync(token);
        var tierComponents = await db.Set<CampaignBenefitTierComponent>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.TierId).ThenBy(x => x.ComponentOrder).ToArrayAsync(token);
        var tierGifts = await db.Set<CampaignBenefitTierGift>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.TierId).ThenBy(x => x.GiftOrder).ToArrayAsync(token);
        var plans = await db.Set<CampaignFundingPlan>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.PlanId).ToArrayAsync(token);
        var allocations = await db.Set<CampaignFundingAllocation>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.PlanId).ThenBy(x => x.AllocationOrder).ToArrayAsync(token);
        var valuations = await db.Set<CampaignGiftValuation>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.BenefitId).ThenBy(x => x.ValuationId).ToArrayAsync(token);
        var limits = await db.Set<CampaignLimits>().SingleOrDefaultAsync(x => x.RevisionId == revisionId, token);
        var benefitCaps = await db.Set<CampaignBenefitCap>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.BenefitId).ThenBy(x => x.Unit).ToArrayAsync(token);
        var tierCaps = await db.Set<CampaignTierCap>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.TierId).ThenBy(x => x.CapId).ToArrayAsync(token);
        var funderLimits = await db.Set<CampaignFunderLimit>().Where(x => x.RevisionId == revisionId)
            .OrderBy(x => x.LimitId).ToArrayAsync(token);
        return new RevisionChildRows(benefits, giftItems, targets, combos, shipping, tiers, tierComponents,
            tierGifts, plans, allocations, valuations, limits, benefitCaps, tierCaps, funderLimits);
    }

    private static ContractOperationException ContractRejected() =>
        new(PromotionErrorCodes.ContractTransitionRejected);

    private static void CollectGiftRow(GiftRowInput row, HashSet<Guid> offerIds,
        HashSet<BundleRevisionKey> bundleKeys)
    {
        if (row.RowKind == "offer" && row.OfferId is { } offerId) offerIds.Add(offerId);
        else if (row.RowKind == "bundle" && row.BundleId is { } bundleId
            && row.BundleRevision is { } bundleRevision)
            bundleKeys.Add(new BundleRevisionKey(bundleId, bundleRevision));
    }

    private static void CollectGiftRow(GiftRowInput row, HashSet<Guid> offerIds,
        HashSet<BundleRevisionKey> bundleKeys, Dictionary<Guid, decimal> quantities,
        Dictionary<BundleRevisionKey, decimal> bundleQuantities)
    {
        CollectGiftRow(row, offerIds, bundleKeys);
        if (row.RowKind == "offer" && row.OfferId is { } offerId)
            quantities[offerId] = quantities.TryGetValue(offerId, out var current)
                ? current + row.Quantity : row.Quantity;
        else if (row.RowKind == "bundle" && row.BundleId is { } bundleId && row.BundleRevision is { } revision)
        {
            var key = new BundleRevisionKey(bundleId, revision);
            bundleQuantities[key] = bundleQuantities.GetValueOrDefault(key) + row.Quantity;
        }
    }

    private static HashSet<Guid> PartnerIdsOf(CampaignContractDocument document)
    {
        var ids = new HashSet<Guid>();
        foreach (var plan in document.FundingPlans ?? [])
        {
            if (plan is null) continue;
            foreach (var allocation in plan.Allocations ?? [])
                if (allocation is { PartyType: "partner", PartyId: { } partyId }) ids.Add(partyId);
        }
        if (document.Limits is { FunderLimits: { } funders })
            foreach (var funder in funders)
                if (funder is { FunderKind: "partner", PartyId: { } partyId }) ids.Add(partyId);
        return ids;
    }

    private async Task<CommercialCampaign> RequireCampaignAsync(PromotionCampaignScope scope, bool tracked,
        CancellationToken token)
    {
        if (scope.CampaignId == Guid.Empty || scope.CallerSellerId == Guid.Empty) Invalid();
        IQueryable<CommercialCampaign> query = db.Set<CommercialCampaign>();
        if (!tracked) query = query.AsNoTracking();
        return await query.SingleOrDefaultAsync(x => x.CampaignId == scope.CampaignId
            && (scope.CallerSellerId == null || x.SellerPartyId == scope.CallerSellerId), token)
            ?? throw new ContractOperationException(PromotionErrorCodes.Missing);
    }

    private static DateTimeOffset Canonical(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - utc.Ticks % 10, TimeSpan.Zero);
    }

    private static string Id(Guid? value) => value?.ToString("D") ?? "-";
    private static string Int(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "-";
    private static string Short(short? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "-";
    private static string Long(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "-";
    private static string Dec(decimal? value) => value?.ToString("0.############################",
        CultureInfo.InvariantCulture) ?? "-";
    private static string Ticks(DateTimeOffset? value) =>
        value?.UtcTicks.ToString(CultureInfo.InvariantCulture) ?? "-";
    private static string Date(DateOnly? value) => value?.ToString("O", CultureInfo.InvariantCulture) ?? "-";
    private static string Time(TimeOnly? value) => value?.ToString("O", CultureInfo.InvariantCulture) ?? "-";

    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
