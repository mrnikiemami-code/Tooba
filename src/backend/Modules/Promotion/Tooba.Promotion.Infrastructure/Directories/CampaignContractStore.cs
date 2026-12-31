using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Persistence;
using Tooba.Catalog.Contracts;
using Tooba.Localization.Contracts.Ports;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Party.Contracts.Ports;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Durable S11 contract revision store: frozen document persistence, lifecycle and scope digest.</summary>
internal sealed partial class CampaignContractStore(PromotionDbContext db, IClock clock, IIdGenerator ids,
    IPromotionUseCaseGuard guard, ICommercialPartnerRegistry partners,
    IOfferGiftEligibilityLookup giftEligibility, IOfferLookupGateway offers,
    IOfferBundleLookup bundles, IPriceLookupGateway prices, IPromotionItemScopeResolver scopeResolver,
    ILanguageLookup languages, ICurrentEdition? edition = null, ICatalogCartQuantityPolicyGateway? giftQuantityPolicies = null,
    ICurrencyReferenceReader? currencyReferences = null, ICurrentCommerceContext? commerce = null,
    IIntegrationEventSerializer? economicEvents = null, ICurrentStoreCommerceContext? economicStore = null)
    : ICampaignContractStore, ICampaignEligibilityRecovery
{
    private const string ZeroFingerprint = "0000000000000000000000000000000000000000000000000000000000000000";

    private sealed record ResolvedReferences(
        IReadOnlySet<Guid> EligiblePartnerIds,
        IReadOnlyDictionary<Guid, Guid> OfferSuppliers,
        IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference> Bundles,
        IReadOnlyDictionary<Guid, OfferReference> GiftReferenceOffers);

    // Persisted target-predicate scope bound to a contract revision, plus its canonical member groups
    // and the readable seller-facing condition tree derived from the same frozen conditions.
    private sealed record PersistedScope(
        PromotionItemScopeSpec? Spec,
        IReadOnlyList<CampaignParticipationScopeGroup> Groups,
        CampaignParticipationConditionSummary Conditions,
        IAsyncEnumerable<PromotionItemScopeDirect>? DirectBatches = null,
        PromotionStoredScopeSelector? StoredSelector = null,
        IReadOnlyList<ScopedBundleKey>? BundleRevisions = null);

    private sealed record TargetLeaf(string Fact, string Operator, IReadOnlyList<Guid> Ids);

    private sealed record GiftCommitmentRow(BenefitInput Benefit, FundingPlanInput Plan, string Authority,
        GiftRowInput Row, bool IsTier);

    /// <summary>Promotion infrastructure public member.</summary>
    public async Task<CampaignContractSnapshot> GetAsync(PromotionCampaignScope scope, CancellationToken token, Guid? revisionId = null)
    {
        if (scope.CampaignId == Guid.Empty || scope.CallerSellerId == Guid.Empty
            || scope.OwnerSellerId == Guid.Empty || revisionId == Guid.Empty) Invalid();
        await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.RepeatableRead, token);
        var campaign = await RequireCampaignAsync(scope, false, token);
        var revisions = db.Set<CampaignContractRevision>().AsNoTracking()
            .Where(x => x.CampaignId == campaign.CampaignId);
        var revision = revisionId is { } exact
            ? await revisions.SingleOrDefaultAsync(x => x.RevisionId == exact, token)
            : await revisions.OrderByDescending(x => x.RevisionNumber).FirstOrDefaultAsync(token);
        if (revisionId.HasValue && revision is null)
            throw new ContractOperationException(PromotionErrorCodes.Missing);
        var document = revision is null ? null : await ReadDocumentAsync(revision, token);
        IReadOnlyList<CampaignGiftCommitmentView> commitments = revision is null ? [] : await ReadGiftCommitmentsAsync(revision.RevisionId, token);
        await tx.CommitAsync(token);
        return ToSnapshot(campaign, revision, document) with { GiftCommitments = commitments };
    }

    /// <summary>Promotion infrastructure public member.</summary>
    public Task<CampaignParticipationTerms?> GetParticipationTermsAsync(Guid campaignId,
        long revisionNumber, CancellationToken token) =>
        ReadParticipationTermsAsync(campaignId, revisionNumber, requireCurrentScope: false, token);

    public Task<CampaignParticipationTerms?> GetCurrentParticipationTermsAsync(Guid campaignId,
        long revisionNumber, CancellationToken token) =>
        ReadParticipationTermsAsync(campaignId, revisionNumber, requireCurrentScope: true, token);

    private async Task<CampaignParticipationTerms?> ReadParticipationTermsAsync(Guid campaignId,
        long revisionNumber, bool requireCurrentScope, CancellationToken token)
    {
        if (campaignId == Guid.Empty || revisionNumber < 1) return null;
        await using var readTx = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token) : null;
        var campaign = await db.Set<CommercialCampaign>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId, token);
        if (campaign is null) return null;
        var revision = await db.Set<CampaignContractRevision>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId && x.RevisionNumber == revisionNumber, token);
        if (revision is null || revision.SellerPartyId != campaign.SellerPartyId || revision.ConfirmedAt is null)
            return null;
        try
        {
            var frozen = await db.Set<CampaignConsentScopeSnapshot>().AsNoTracking()
                .SingleOrDefaultAsync(x => x.RevisionId == revision.RevisionId, token);
            var current = campaign.Status == CampaignStatuses.Confirmed && campaign.ConfirmedRevision == revisionNumber
                && revision.Lifecycle is (CampaignContractLifecycles.Confirmed
                    or CampaignContractLifecycles.Published or CampaignContractLifecycles.Active)
                && campaign.ParticipationDeadline == revision.ParticipationDeadline
                && string.Equals(campaign.ParticipationFingerprint, revision.TermsFingerprint, StringComparison.Ordinal);
            if ((requireCurrentScope || frozen is null) && !current) return null;
            if (frozen is not null && !string.Equals(frozen.TermsFingerprint, revision.TermsFingerprint, StringComparison.Ordinal))
                return null;

            // A current response still checks mutable live scope. A historical read verifies the
            // original material against revision-owned economic rows, not the successor draft.
            var scopeMaterial = requireCurrentScope || frozen is null
                ? await BuildScopeMaterialAsync(campaignId, token) : frozen.ScopeMaterial;
            if (requireCurrentScope && frozen is not null
                && !string.Equals(scopeMaterial, frozen.ScopeMaterial, StringComparison.Ordinal)) return null;
            var document = await ReadDocumentAsync(revision, token, verifyFingerprint: true,
                verifiedScopeMaterial: scopeMaterial);
            CampaignConsentScopeStore.Metadata metadata;
            if (frozen is not null)
                metadata = CampaignConsentScopeStore.ReadMetadata(frozen);
            else
            {
                // Legacy current confirmations only; never manufacture historical membership.
                var persisted = await BuildPersistedScopeAsync(campaign, token, materializeForRecipients: false, expectedCurrency: revision.Currency);
                metadata = new CampaignConsentScopeStore.Metadata(persisted.Groups, persisted.Conditions);
            }
            if (requireCurrentScope && !CampaignConsentScopeStore.HasCompleteConditions(
                metadata.Conditions, scopeMaterial, revision.Currency)) return null;
            var terms = new CampaignParticipationTerms(revision.RevisionId, revision.RevisionNumber,
                revision.Lifecycle, revision.Currency, revision.Market, revision.EffectiveFrom,
                revision.EffectiveTo, revision.ParticipationDeadline, revision.TermsFingerprint,
                document, metadata.Groups, metadata.Conditions, metadata.ConditionSemanticFingerprint, metadata.SemanticTermsFingerprint,
                metadata.CurrencyDecimalPlaces, revision.AllowSellerGiftReplacement);
            if (readTx is not null) await readTx.CommitAsync(token);
            return terms;
        }
        catch (ContractOperationException)
        {
            return null;
        }
    }

    /// <summary>Promotion infrastructure public member.</summary>
    public async Task<CampaignContractSnapshot> SaveDraftAsync(PromotionCampaignScope scope, long expectedRevision,
        string name, DateTimeOffset effectiveFrom, DateTimeOffset? effectiveTo, string? market,
        CampaignContractDocument document, CancellationToken token, CampaignContractProfile? profile = null)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        if (scope.CampaignId == Guid.Empty || scope.CallerSellerId == Guid.Empty
            || scope.OwnerSellerId == Guid.Empty || document is null) Invalid();

        var normalized = NormalizeDocument(document);
        var from = Canonical(effectiveFrom);
        DateTimeOffset? to = effectiveTo is { } endValue ? Canonical(endValue) : null;
        var marketValue = market?.Trim();
        if (marketValue is { Length: 0 }) Invalid();

        try
        {
            await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.Serializable, token);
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
            CampaignContractDocument? previousDocument = null;
            IReadOnlyDictionary<Guid, Guid>? previousGiftSuppliers = null;
            if (latest is not null)
            {
                previousDocument = await ReadDocumentAsync(latest, token);
                var storedGifts = await db.Set<CampaignBenefitGiftItem>().AsNoTracking()
                    .Where(x => x.RevisionId == latest.RevisionId)
                    .Select(x => new { x.GiftItemId, x.SupplierPartyId }).ToArrayAsync(token);
                var storedTierGifts = await db.Set<CampaignBenefitTierGift>().AsNoTracking()
                    .Where(x => x.RevisionId == latest.RevisionId)
                    .Select(x => new { x.TierGiftId, x.SupplierPartyId }).ToArrayAsync(token);
                var suppliers = storedGifts.Where(x => x.SupplierPartyId.HasValue)
                    .ToDictionary(x => x.GiftItemId, x => x.SupplierPartyId!.Value);
                foreach (var tierGift in storedTierGifts.Where(x => x.SupplierPartyId.HasValue))
                    suppliers[tierGift.TierGiftId] = tierGift.SupplierPartyId!.Value;
                previousGiftSuppliers = suppliers;
            }
            // An omitted profile (legacy clients that only save the document) must never wipe an
            // already-persisted translation/description; explicit clears come only with a profile.
            string? localizedNamesJson;
            string? profileDescription;
            bool combinableWithCampaigns;
            bool allowSellerGiftReplacement;
            if (profile is null)
            {
                localizedNamesJson = latest?.LocalizedNamesJson;
                profileDescription = latest?.Description;
                combinableWithCampaigns = latest?.CombinableWithCampaigns ?? false;
                allowSellerGiftReplacement = latest?.AllowSellerGiftReplacement ?? false;
            }
            else
            {
                localizedNamesJson = await CanonicalLocalizedNamesAsync(profile.Names, token);
                profileDescription = string.IsNullOrWhiteSpace(profile.Description) ? null : profile.Description.Trim();
                if (profileDescription is { Length: > 2000 }) Invalid();
                combinableWithCampaigns = profile.CombinableWithCampaigns;
                allowSellerGiftReplacement = profile.AllowSellerGiftReplacement;
            }

            var references = await ResolveReferencesAsync(normalized, campaign.SellerPartyId, token);
            ValidateGiftOfferAuthority(scope, campaign.SellerPartyId, normalized, references,
                previousDocument, previousGiftSuppliers);
            // The immutable predecessor retains every physical row. The successor must own new
            // keys, including all internal references, rather than replaying the old primary keys.
            if (latest is not { IsDraft: true })
                normalized = CampaignContractRevisionIdentity.Clone(normalized, ids.NewId);
            var typedScope = await RequireTypedConditionScopeAsync(campaign, normalized.Currency, token);
            await RequireTierQuantityPrecisionAsync(campaign, normalized, token);
            normalized = (await RequireScopedPriceMatrixAsync(campaign, normalized, confirming: false, token, typedScope)).Document;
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
                    var supplier = ResolveGiftSupplier(g, references);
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
                            tierGiftOrder++, g, ResolveGiftSupplier(g, references)));
                    foreach (var cap in t.Caps)
                        tierCapRows.Add(CampaignTierCap.Create(targetRevisionId, tier.TierId, cap));
                }
                foreach (var cap in b.Caps)
                    benefitCapRows.Add(CampaignBenefitCap.Create(targetRevisionId, cap));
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

            revision.UpdateProfile(localizedNamesJson, profileDescription, combinableWithCampaigns, now,
                allowSellerGiftReplacement);
            var fingerprint = CampaignContractFingerprint.Compute(scopeMaterial, revision, benefitRows, giftRows,
                targetRows, comboRows, shippingRows, tierRows, tierComponentRows, tierGiftRows, planRows,
                allocationRows, [], limitsRow, benefitCapRows, tierCapRows, funderLimitRows);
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
                await InvalidatePendingGiftReplacementProposalsAsync(
                    openRequests.Select(x => x.RequestId).ToArray(), now, token);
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
                planRows.ToArray(), allocationRows.ToArray(), limitsRow,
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
    public Task<CampaignContractTransitionResult> TransitionAsync(PromotionCampaignScope scope,
        long expectedRevision, Guid revisionId, string nextStatus, string? reason, Guid? actorPartyId,
        CancellationToken token) => TransitionCoreAsync(scope, expectedRevision, revisionId, nextStatus, reason,
            actorPartyId, null, null, token);

    // Server-only, not registered or exposed by the S11 command or transport. Owner proof
    // must be produced before entering the existing serializable transition.
    internal Task<CampaignContractTransitionResult> TransitionEconomicAsync(PromotionCampaignScope scope,
        long expectedRevision, Guid revisionId, string nextStatus, string? reason, Guid actorPartyId,
        CampaignEconomicPublicationApproval approval, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(approval);
        ArgumentNullException.ThrowIfNull(budget);
        return TransitionCoreAsync(scope, expectedRevision, revisionId, nextStatus, reason, actorPartyId, approval, budget, token);
    }

    private async Task<CampaignContractTransitionResult> TransitionCoreAsync(PromotionCampaignScope scope,
        long expectedRevision, Guid revisionId, string nextStatus, string? reason, Guid? actorPartyId,
        CampaignEconomicPublicationApproval? approval, ICampaignCompositionWorkBudget? budget, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (db.ChangeTracker.HasChanges()) Invalid();
        if (scope.CampaignId == Guid.Empty || scope.CallerSellerId == Guid.Empty
            || scope.OwnerSellerId == Guid.Empty || revisionId == Guid.Empty
            || string.IsNullOrWhiteSpace(nextStatus) || !CampaignContractLifecycles.All.Contains(nextStatus))
            Invalid();

        try
        {
            await using var tx = await CampaignWorkspaceStoreTransaction.BeginAsync(db, IsolationLevel.Serializable, token,
                protectBorrowedWritesWith: ids);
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
            // The exact rule definitions used by the fingerprint are also the freeze input.
            // Confirmation never mutates those definitions inside this serializable transaction.
            var ruleShape = nextStatus == CampaignContractLifecycles.Confirmed
                ? await ReadEligibilityRuleShapeAsync(revision.CampaignId, token) : null;
            var verifiedScopeMaterial = advancingTerms
                ? await BuildScopeMaterialAsync(revision.CampaignId, token, ruleShape) : null;
            string? conditionSemanticFingerprint = null;
            string? semanticScope = null;
            string? semanticTermsFingerprint = null;
            int? frozenCurrencyScale = null;
            if (nextStatus == CampaignContractLifecycles.Confirmed && RequiresSellerParticipation(campaign))
            {
                var ruleSemantics = await ReadConditionSemanticFingerprintAsync(campaign.CampaignId, token);
                conditionSemanticFingerprint = ruleSemantics.Conditions;
                var customerSemanticFingerprint = await ReadCustomerSemanticFingerprintAsync(campaign.CampaignId, token);
                semanticScope = $"scope-semantic-v1|{ruleSemantics.Rules}|{customerSemanticFingerprint}";
            }
            var document = await ReadDocumentAsync(revision, token, verifyFingerprint: advancingTerms,
                verifiedScopeMaterial: verifiedScopeMaterial, semanticScopeMaterial: semanticScope,
                captureSemanticFingerprint: result => semanticTermsFingerprint = result);
            var participationConfirmation = false;
            List<CampaignGiftCommitment>? giftCommitments = null;
            List<CampaignGiftCommitmentShare>? giftCommitmentShares = null;
            if (nextStatus == CampaignContractLifecycles.Confirmed)
            {
                if (document.Benefits is not { Count: > 0 } || document.Benefits.Any(b => b is null))
                    throw new ContractOperationException(PromotionErrorCodes.CampaignConfirmRejected);
                if (RequiresSellerParticipation(campaign)
                    && (revision.ParticipationDeadline is not { } deadline
                        || deadline <= now || deadline >= revision.EffectiveFrom))
                    throw new ContractOperationException(PromotionErrorCodes.CampaignConfirmRejected);
                var qualificationScope = await RequireTypedConditionScopeAsync(campaign, revision.Currency, token);
                await RequireTierQuantityPrecisionAsync(campaign, document, token);
                var scoped = await RequireScopedPriceMatrixAsync(campaign, document, confirming: true, token,
                    qualificationScope);
                document = scoped.Document;
                var references = await ValidateFrozenReferencesAsync(revision, document, token);
                (giftCommitments, giftCommitmentShares) = await PrepareGiftCommitmentsAsync(revision,
                    campaign, document, references, now, token);
                if (RequiresSellerParticipation(campaign))
                    frozenCurrencyScale = giftCommitments.FirstOrDefault()?.CurrencyDecimalPlaces
                        ?? await ReadActiveCurrencyScaleAsync(revision.Currency, token);
                if (semanticTermsFingerprint is not null)
                    semanticTermsFingerprint = CompareFrozenCommitmentTerms(semanticTermsFingerprint, giftCommitments, giftCommitmentShares, frozenCurrencyScale);
                if (RequiresSellerParticipation(campaign))
                {
                    var responseDeadline = revision.ParticipationDeadline!.Value;
                    var persistedScope = qualificationScope ?? await BuildPersistedScopeAsync(campaign, token, expectedCurrency: revision.Currency);
                    var recipients = await ResolveParticipationRecipientsAsync(campaign, revision, document,
                        references, persistedScope, scoped.Proof, token);
                    var frozenConditions = await FreezeConditionProductLabelsAsync(persistedScope.Conditions, token);
                    await CampaignConsentScopeStore.FreezeAsync(db, revision, verifiedScopeMaterial!,
                        persistedScope.Groups, frozenConditions, token, conditionSemanticFingerprint, semanticTermsFingerprint, frozenCurrencyScale);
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
                    await InvalidatePendingGiftReplacementProposalsAsync(
                        openRequests.Select(x => x.RequestId).ToArray(), now, token);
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

            var economic = approval is null ? null : await PrepareEconomicPublicationAsync(campaign, revision,
                nextStatus, actorPartyId, approval, budget!, advancing: true, token);
            if (economic is not null) now = economic.At;
            var fromStatus = revision.Lifecycle;
            if (!participationConfirmation)
                campaign.BumpRevision(expectedRevision, now);
            revision.TransitionTo(nextStatus, now);
            var transition = CampaignContractTransition.Create(ids.NewId(), revision.RevisionId, fromStatus,
                nextStatus, actorPartyId, reason, now, revision.TermsFingerprint);
            db.Set<CampaignContractTransition>().Add(transition);
            await db.SaveChangesAsync(token);
            var eligibility = ruleShape is not null
                ? await FreezeEligibilityAsync(revision, ruleShape, token) : null;
            if (giftCommitments is { Count: > 0 })
            {
                db.Set<CampaignGiftCommitment>().AddRange(giftCommitments);
                db.Set<CampaignGiftCommitmentShare>().AddRange(giftCommitmentShares!);
                await db.SaveChangesAsync(token);
            }
            if (eligibility is not null)
                await FreezeRewardAsync(revision, eligibility, document, giftCommitments ?? [],
                    giftCommitmentShares ?? [], frozenCurrencyScale, token);
            if (economic is not null) await ApplyEconomicPublicationAsync(campaign, revision, economic, budget!, token);
            var commitments = await ReadGiftCommitmentsAsync(revision.RevisionId, token);
            if (economic is not null) RequireEconomicScope(economic);
            await tx.CommitAsync(token);
            return new CampaignContractTransitionResult(ToSnapshot(campaign, revision, document) with { GiftCommitments = commitments },
                transition.TransitionId);
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.LockNotAvailable } }
            || ex is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.LockNotAvailable })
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
            foreach (var g in b.GiftItems) CollectGiftReferenceRow(g, giftOfferIds, bundleKeys);
            foreach (var t in b.Tiers)
                foreach (var g in t.Gifts) CollectGiftReferenceRow(g, giftOfferIds, bundleKeys);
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

        var targetOfferIds = document.Benefits.SelectMany(b => b.SetPriceTargets)
            .Where(t => t.OfferId.HasValue).Select(t => t.OfferId!.Value).ToHashSet();
        var allOfferIds = giftOfferIds.Concat(targetOfferIds).Distinct().ToArray();
        var offerSuppliers = new Dictionary<Guid, Guid>();
        var giftReferenceOffers = new Dictionary<Guid, OfferReference>();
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
                if (!resolved.TryGetValue(offerId, out var offer) || offer is null
                    || offer.Status != OfferStatus.Active || offer.SellerPartyId == Guid.Empty)
                    Invalid();
                offerSuppliers[offerId] = offer.SellerPartyId;
                giftReferenceOffers[offerId] = offer;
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
                    || definition.BundleId != key.BundleId || definition.BundleRevision != key.BundleRevision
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

        foreach (var b in document.Benefits)
        {
            foreach (var g in b.GiftItems) ValidateBundleReferenceSeller(g, resolvedBundles, offerSuppliers);
            foreach (var t in b.Tiers)
                foreach (var g in t.Gifts) ValidateBundleReferenceSeller(g, resolvedBundles, offerSuppliers);
        }

        var giftBundles = document.Benefits.SelectMany(b => b.GiftItems.Concat(b.Tiers.SelectMany(t => t.Gifts)))
            .Where(row => row.RowKind == "bundle")
            .Select(row => new BundleRevisionKey(row.BundleId!.Value, row.BundleRevision!.Value))
            .Distinct().Select(key => resolvedBundles[key]).ToArray();
        await ValidateGiftBundleComponentsAsync(giftBundles, token);
        await RequireGiftQuantityPoliciesAsync(document, giftReferenceOffers, token);
        return new ResolvedReferences(eligible, offerSuppliers, resolvedBundles, giftReferenceOffers);
    }

    // Gift admission is separate from Catalog's generic bundle/sale availability. No stock is
    // reserved here and a temporary stock shortage does not revoke gift capability.
    private async Task ValidateGiftBundleComponentsAsync(
        IReadOnlyCollection<BundleDefinitionReference> definitions, CancellationToken token)
    {
        if (definitions.Count == 0) return;
        foreach (var definition in definitions)
        {
            if (!definition.IsPublishable || definition.CompositionMode != BundleCompositionMode.FixedAllOf
                || definition.Components is not { Count: > 0 } components
                || components.Any(component => component.OfferId == Guid.Empty || component.Quantity <= 0m
                    || component.SellerPartyId != definition.SellerPartyId)
                || components.Select(component => component.OfferId).Distinct().Count() != components.Count)
                Invalid();
        }

        var ids = definitions.SelectMany(definition => definition.Components)
            .Select(component => component.OfferId).Distinct().ToArray();
        var references = await offers.FindOffersBatchAsync(ids, token)
            ?? new Dictionary<Guid, OfferReference>();
        var facts = await giftEligibility.GetOfferGiftEligibilityBatchAsync(ids, token)
            ?? new Dictionary<Guid, OfferGiftEligibilityFact>();
        foreach (var component in definitions.SelectMany(definition => definition.Components))
        {
            if (!references.TryGetValue(component.OfferId, out var reference) || reference is null
                || reference.OfferId != component.OfferId || reference.Status != OfferStatus.Active
                || reference.SellerPartyId != component.SellerPartyId
                || !facts.TryGetValue(component.OfferId, out var fact) || fact is null
                || fact.OfferId != component.OfferId || !fact.Exists || !fact.GiftCapable || !fact.EligibleForGift)
                Invalid();
        }
    }

    // A reference that was valid in the draft can be revoked or change supplier before confirmation.
    // Do not advance a frozen document using different supplier facts from the original save.
    private async Task<ResolvedReferences> ValidateFrozenReferencesAsync(CampaignContractRevision revision,
        CampaignContractDocument document, CancellationToken token)
    {
        var references = await ResolveReferencesAsync(document, revision.SellerPartyId, token);
        var storedGifts = await db.Set<CampaignBenefitGiftItem>().AsNoTracking()
            .Where(x => x.RevisionId == revision.RevisionId).ToArrayAsync(token);
        var storedTierGifts = await db.Set<CampaignBenefitTierGift>().AsNoTracking()
            .Where(x => x.RevisionId == revision.RevisionId).ToArrayAsync(token);
        var storedTiers = await db.Set<CampaignBenefitTier>().AsNoTracking()
            .Where(x => x.RevisionId == revision.RevisionId).ToArrayAsync(token);
        var storedById = storedGifts.ToDictionary(x => x.GiftItemId);
        var storedTierGiftById = storedTierGifts.ToDictionary(x => x.TierGiftId);
        var storedTierById = storedTiers.ToDictionary(x => x.TierId);
        var documentBenefitIds = (document.Benefits ?? []).Select(x => x.BenefitId).ToHashSet();
        if (storedTiers.Any(x => !documentBenefitIds.Contains(x.BenefitId))) Invalid();
        var documentGiftIds = new HashSet<Guid>();
        var documentTierGiftIds = new HashSet<Guid>();
        foreach (var benefit in document.Benefits ?? [])
        {
            var plan = EffectivePlan(document, benefit.BenefitId) ?? throw new ContractOperationException(
                PromotionErrorCodes.CampaignValidation);
            var authority = CampaignContractRules.ExpectedGiftOfferAuthority(plan.Allocations ?? []);
            foreach (var row in benefit.GiftItems ?? [])
            {
                documentGiftIds.Add(row.RowId);
                var supplier = ResolveGiftSupplier(row, references);
                // A platform-owned campaign may nominate a supplier-funded gift; on seller-owned
                // campaigns the supplier must remain that owner.
                if (authority == "supplier" && revision.SellerPartyId is not null
                    && supplier != revision.SellerPartyId) Invalid();
                if (!storedById.TryGetValue(row.RowId, out var stored)
                    || stored.BenefitId != benefit.BenefitId || stored.RowKind != row.RowKind
                    || stored.OfferId != row.OfferId || stored.BundleId != row.BundleId
                    || stored.BundleRevision != row.BundleRevision || stored.Quantity != row.Quantity
                    || stored.SupplierPartyId != supplier)
                    Invalid();
            }
            foreach (var tier in benefit.Tiers ?? [])
            {
                // A tier gift is authorized only under its exact persisted tier/benefit/revision parent.
                if (!storedTierById.TryGetValue(tier.TierId, out var storedTier)
                    || storedTier.BenefitId != benefit.BenefitId)
                    Invalid();
                foreach (var row in tier.Gifts ?? [])
                {
                    documentTierGiftIds.Add(row.RowId);
                    var supplier = ResolveGiftSupplier(row, references);
                    if (authority == "supplier" && revision.SellerPartyId is not null
                        && supplier != revision.SellerPartyId) Invalid();
                    if (!storedTierGiftById.TryGetValue(row.RowId, out var stored)
                        || stored.TierId != tier.TierId || stored.RowKind != row.RowKind
                        || stored.OfferId != row.OfferId || stored.BundleId != row.BundleId
                        || stored.BundleRevision != row.BundleRevision || stored.Quantity != row.Quantity
                        || stored.SupplierPartyId != supplier)
                        Invalid();
                }
            }
        }
        if (storedGifts.Length != documentGiftIds.Count || storedTierGifts.Length != documentTierGiftIds.Count
            || storedGifts.Any(x => !documentGiftIds.Contains(x.GiftItemId))
            || storedTierGifts.Any(x => !documentTierGiftIds.Contains(x.TierGiftId)))
            Invalid();
        return references;
    }

    // The recipient population is derived only from persisted item-scope predicates and frozen
    // gift suppliers; a browser-supplied recipient list or scope digest is never trusted.
    private async Task<SortedDictionary<Guid, SortedSet<string>>> ResolveParticipationRecipientsAsync(
        CommercialCampaign campaign, CampaignContractRevision revision, CampaignContractDocument document,
        ResolvedReferences references, PersistedScope persisted, PromotionScopedPriceProof? matrixProof,
        CancellationToken token)
    {
        IReadOnlyList<Guid> selling;
        try
        {
            if (document.Benefits.Any(b => b.SetPriceScopeMode == "items"))
            {
                // Every Items matrix, including Offer-only and mixed shapes, derives recipients from
                // the same validated confirmation proof rather than a separate listing inference.
                var proof = matrixProof ?? throw ScopeRejected();
                var bundleKeys = persisted.BundleRevisions ?? [];
                if (!proof.Complete || proof.Bundles is null
                    || !proof.Bundles.Select(x => x.Key).ToHashSet().SetEquals(bundleKeys)
                    || proof.Bundles.Count != bundleKeys.Count
                    || proof.Offers.Count + proof.Bundles.Count > CampaignScopedPriceMatrix.MaximumOffers)
                    throw ScopeRejected();
                var matrices = document.Benefits.Where(b => b.SetPriceScopeMode == "items").ToArray();
                if (matrices.Length == 0) throw ScopeRejected();
                foreach (var matrix in matrices)
                {
                    var binding = CampaignScopedPriceMatrix.RequireExactTargets(proof.Complete, proof.Offers,
                        matrix.SetPriceTargets, campaign.Market, revision.Currency, campaign.SellerPartyId, proof.Bundles);
                    if (matrix.SetPriceScopeBinding != binding) throw ScopeRejected();
                }
                selling = proof.Offers.Select(x => x.SellerId).Concat(proof.Bundles.Select(x => x.SellerId))
                    .Distinct().OrderBy(x => x).ToArray();
                if (selling.Count == 0 || selling.Any(id => id == Guid.Empty
                    || campaign.SellerPartyId is { } owner && id != owner))
                    throw ScopeRejected();
            }
            else if (persisted.BundleRevisions is { Count: > 0 })
            {
                throw ScopeRejected();
            }
            else selling = persisted.DirectBatches is { } batches
                ? await scopeResolver.ListEligibleSellersFromDirectBatchesAsync(campaign.SellerPartyId, revision.Currency, batches, token)
                : persisted.StoredSelector is { } stored
                    ? await scopeResolver.ListEligibleSellersFromStoredDynamicAsync(campaign.SellerPartyId,
                        revision.Currency, stored, new StoredScopeProbe(db, persisted.Groups), token)
                    : await scopeResolver.ListAllEligibleSellerIdsAsync(campaign.SellerPartyId,
                        revision.Currency, persisted.Spec ?? throw ScopeRejected(), token);
            if (selling is null) throw ScopeRejected();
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
        CancellationToken token, bool materializeForRecipients = true, string? expectedCurrency = null,
        bool forceMatrixScope = false)
    {
        var rules = await db.Promotions.AsNoTracking()
            .Where(x => x.CampaignId == campaign.CampaignId && x.RuleSchemaVersion == 1)
            .OrderBy(x => x.PromotionId).ToArrayAsync(token);
        if (rules.Length == 0)
        {
            if (forceMatrixScope) throw ScopeRejected();
            return AllItemsScope();
        }
        if (forceMatrixScope && rules.Length != 1) throw ScopeRejected();
        var ruleIds = rules.Select(x => x.PromotionId).ToArray();
        var draftVersionIds = await db.Set<PromotionVersion>().AsNoTracking()
            .Where(x => ruleIds.Contains(x.PromotionId) && x.State == "draft")
            .Select(x => x.PromotionVersionId).ToArrayAsync(token);
        if (draftVersionIds.Length == 0 || forceMatrixScope && draftVersionIds.Length != 1) throw ScopeRejected();
        var nodes = await db.Set<PromotionConditionNode>().AsNoTracking()
            .Where(x => draftVersionIds.Contains(x.PromotionVersionId))
            .OrderBy(x => x.Depth).ThenBy(x => x.SortOrder).ThenBy(x => x.NodeId).ToArrayAsync(token);
        var allTargetNodes = nodes.Where(x => x.NodeKind == "predicate" &&
            (x.PredicateFamily == "target" || x.PredicateFamily == PromotionConditionNode.SalePriceFamily
                || x.PredicateFamily == PromotionConditionNode.BundleRevisionFamily))
            .ToArray();
        var scopedVersions = allTargetNodes.Select(x => x.PromotionVersionId).Distinct().ToArray();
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
        // The approved workspace persists an AND envelope with exactly two ordered groups:
        // item scope first, qualifying conditions second. Only the first determines the item
        // population; conditions remain in the readable letter and the material fingerprint.
        var root = roots[0];
        var top = childrenByParent.GetValueOrDefault(root.NodeId) ?? [];
        var approvedEnvelope = root.GroupOperator == "all" && top.Length == 2
            && top[0].SortOrder == 0 && top[1].SortOrder == 1
            && top[0].NodeKind == "group" && top[1].NodeKind == "group";
        if (forceMatrixScope && !approvedEnvelope) throw ScopeRejected();
        var scopeRoot = approvedEnvelope ? top[0] : root;
        var scopeChildren = childrenByParent.GetValueOrDefault(scopeRoot.NodeId) ?? [];
        var productNodes = nodes.Where(x => x.PredicateFamily == PromotionConditionNode.ProductQuantityFamily).ToArray();
        if (productNodes.Length > 0 && (!approvedEnvelope || productNodes.Any(x =>
            x.PromotionVersionId != versionId || !AncestorChain(x, byId).Any(a => a.NodeId == top[1].NodeId))))
            throw ScopeRejected();
        var priceNodes = nodes.Where(x => x.PredicateFamily == PromotionConditionNode.SalePriceFamily).ToArray();
        if (priceNodes.Length > 0 && (!approvedEnvelope || priceNodes.Any(x =>
            x.PromotionVersionId != versionId || !AncestorChain(x, byId).Any(a => a.NodeId == scopeRoot.NodeId))))
            throw ScopeRejected();
        var bundleNodes = nodes.Where(x => x.PredicateFamily == PromotionConditionNode.BundleRevisionFamily).ToArray();
        if (bundleNodes.Length > 0 && (bundleNodes.Length != 1 || !approvedEnvelope
            || scopeRoot.GroupOperator != "any" || productNodes.Length != 0 || priceNodes.Length != 0
            || bundleNodes.Any(x => x.PromotionVersionId != versionId || x.ParentNodeId != scopeRoot.NodeId
                || x.NodeKind != "predicate" || x.PredicateFact != PromotionConditionNode.BundleRevisionFact
                || x.ComparisonOperator != "in" || x.MemberCount != 0 || x.IncludeDescendants)))
            throw ScopeRejected();
        var bundleOperands = bundleNodes.ToDictionary(x => x.NodeId, x => PromotionBundleRevisionOperands.FromCodes(x.ReferenceCodes));
        IReadOnlyList<ScopedBundleKey>? bundleRevisions = bundleOperands.Count == 0 ? null
            : bundleOperands.Values.Single().Keys;
        var salePrices = priceNodes.ToDictionary(x => x.NodeId, x => ReadSalePriceOperands(x, expectedCurrency));
        var productQuantities = await ReadProductQuantityOperandsAsync(productNodes, token);
        var conditions = BuildConditionSummary(root, childrenByParent, excluding: false, productQuantities: productQuantities, salePrices: salePrices, bundleOperands: bundleOperands);
        if (approvedEnvelope && scopeChildren.Length == 0)
        {
            if (scopeRoot.GroupOperator != "all") throw ScopeRejected();
            return new PersistedScope(new PromotionItemScopeSpec("all", null, null), [], conditions);
        }
        var scopeNodes = approvedEnvelope
            ? versionNodes.Where(x => x.NodeId == scopeRoot.NodeId
                || AncestorChain(x, byId).Any(parent => parent.NodeId == scopeRoot.NodeId)).ToArray()
            : versionNodes;
        var targetNodes = scopeNodes.Where(x => x.NodeKind == "predicate" && x.PredicateFamily == "target").ToArray();
        if (!approvedEnvelope && targetNodes.Length == 0)
        {
            // Legacy rules have no separate scope group; only a single empty all-root is unambiguous.
            if (versionNodes.Length == 1 && root.GroupOperator == "all") return AllItemsScope();
            throw ScopeRejected();
        }

        var targetIds = targetNodes.Select(x => x.NodeId).ToArray();
        var sets = await db.Set<PromotionConditionSelectionSet>().AsNoTracking()
            .Where(x => x.PromotionVersionId == versionId && targetIds.Contains(x.NodeId)).ToArrayAsync(token);
        if (sets.GroupBy(x => x.NodeId).Any(g => g.Count() != 1)) throw ScopeRejected();
        var setByNode = sets.ToDictionary(x => x.NodeId);
        var setIds = sets.Select(x => x.SelectionSetId).ToArray();
        var memberQuery = db.Set<PromotionConditionMember>().AsNoTracking()
            .Where(x => setIds.Contains(x.SelectionSetId));
        // Letter reads never flatten a large scope. Validate exact persisted counts and invalid
        // member identities in SQL, independently of the bounded optional inline preview.
        var actualCounts = await memberQuery.GroupBy(x => x.SelectionSetId)
            .Select(g => new { SelectionSetId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.SelectionSetId, x => x.Count, token);
        if (await memberQuery.AnyAsync(x => x.ReferenceId == Guid.Empty, token)) throw ScopeRejected();
        var includeInline = sets.Sum(x => (long)x.MemberCount) <= 20;
        var approvedDirect = approvedEnvelope && scopeRoot.GroupOperator == "any" && scopeChildren.Length > 0
            && scopeChildren.All(x => x.NodeKind == "predicate" && x.ComparisonOperator == "in"
                && (x.PredicateFamily == "target" && x.PredicateFact is ("offer_id" or "product_id" or "variant_id")
                    || x.PredicateFamily == PromotionConditionNode.BundleRevisionFamily
                        && x.PredicateFact == PromotionConditionNode.BundleRevisionFact));
        if (bundleRevisions is not null && !approvedDirect) throw ScopeRejected();
        var legacyDirect = !approvedEnvelope && targetNodes.Length > 0
            && targetNodes.All(x => x.PredicateFact == "offer_id");
        // All large authored membership stays in Promotion. Direct conditions stream the
        // union/intersection; general boolean predicates use exact membership probes.
        var streamDirect = materializeForRecipients && (!includeInline || forceMatrixScope || bundleRevisions is not null) && (approvedDirect || legacyDirect);
        var probeDynamic = materializeForRecipients && (priceNodes.Length > 0 || (!includeInline || forceMatrixScope) && !streamDirect);
        var loadIds = includeInline;
        var members = !loadIds || setIds.Length == 0
            ? Array.Empty<PromotionConditionMember>()
            : await memberQuery.ToArrayAsync(token);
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
                || !actualCounts.TryGetValue(set.SelectionSetId, out var count)
                || count == 0 || set.MemberCount != count || node.MemberCount != count
                || set.Revision < 1 || node.IncludeDescendants)
                throw ScopeRejected();
            var ids = membersBySet.GetValueOrDefault(set.SelectionSetId) ?? Array.Empty<Guid>();
            if (loadIds && ids.Count != count) throw ScopeRejected();
            if (fact == "offer_id")
            {
                if (op is not ("in" or "all_of")) throw ScopeRejected();
            }
            else if (fact is "product_id" or "variant_id" or "brand_id" or "category_id"
                or "seller_party_id")
            {
                if (op is not ("in" or "not_in" or "eq" or "neq")) throw ScopeRejected();
                if (op is ("eq" or "neq") && count != 1) throw ScopeRejected();
            }
            else
            {
                throw ScopeRejected();
            }
            return new TargetLeaf(fact, op, ids);
        }

        var leaves = targetNodes.Select(x => new ScopedLeaf(x, ToLeaf(x))).ToArray();

        var groupOrder = new[]
        {
            "offer_id", "product_id", "variant_id", "brand_id", "category_id", "seller_party_id"
        };
        var groups = new List<CampaignParticipationScopeGroup>();
        foreach (var fact in groupOrder)
        {
            var matching = leaves.Where(x => x.Leaf.Fact == fact).ToArray();
            if (matching.Length == 0) continue;
            var ids = includeInline ? matching.SelectMany(x => x.Leaf.Ids).Distinct()
                .OrderBy(x => x.ToString("D"), StringComparer.Ordinal).ToArray() : Array.Empty<Guid>();
            var selections = matching.Select(x => setByNode[x.Node.NodeId])
                .Select(x => new CampaignParticipationScopeReference(x.SelectionSetId, x.NodeId, x.Revision, x.MemberCount))
                .ToArray();
            groups.Add(new CampaignParticipationScopeGroup(fact, ids, selections));
        }

        // The approved direct selector is a union of direct Offer/Product/Variant membership
        // leaves. It is not the legacy intersection of offer conditions.
        if (approvedDirect)
        {
            if (!materializeForRecipients || (bundleRevisions is not null && leaves.Length == 0))
                return new PersistedScope(null, groups, conditions, BundleRevisions: bundleRevisions);
            if (streamDirect) return new PersistedScope(null, groups, conditions,
                StreamDirectBatchesAsync(groups, intersectOffers: false, token), BundleRevisions: bundleRevisions);
            IReadOnlyList<Guid> Ids(string fact) => leaves.Where(x => x.Leaf.Fact == fact)
                .SelectMany(x => x.Leaf.Ids).Distinct().OrderBy(x => x).ToArray();
            var direct = new PromotionItemScopeDirect(Ids("offer_id"), Ids("product_id"), Ids("variant_id"),
                null, null, null);
            return new PersistedScope(new PromotionItemScopeSpec("direct", direct, null), groups, conditions,
                BundleRevisions: bundleRevisions);
        }

        var usedFacts = leaves.Select(x => x.Leaf.Fact).Distinct().ToArray();
        if (usedFacts.Contains("offer_id"))
        {
            if (approvedEnvelope || usedFacts.Length != 1) throw ScopeRejected();
            foreach (var leaf in leaves)
            {
                if (AncestorChain(leaf.Node, byId)
                    .Any(n => n.NodeKind != "group" || n.GroupOperator != "all")) throw ScopeRejected();
            }
            if (!loadIds)
            {
                // Legacy offer conditions intersect. Verify nonempty intersection without hydrating rows.
                if (!await memberQuery.GroupBy(x => x.ReferenceId)
                    .Where(g => g.Count() == setIds.Length).AnyAsync(token)) throw ScopeRejected();
                return new PersistedScope(null, groups, conditions, materializeForRecipients
                    ? StreamDirectBatchesAsync(groups, intersectOffers: true, token) : null);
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

        var storedKeys = new Dictionary<PromotionItemScopeSelector, Guid>(ReferenceEqualityComparer.Instance);
        PromotionItemScopeSelector? Build(Guid nodeId)
        {
            var node = byId[nodeId];
            if (node.NodeKind == "predicate")
            {
                if (salePrices.TryGetValue(nodeId, out var price))
                    return new PromotionItemScopeSelector("leaf", null, "salePrice", price.Operator, null,
                        price.Threshold.ToString("G29", CultureInfo.InvariantCulture),
                        price.UpperThreshold?.ToString("G29", CultureInfo.InvariantCulture), price.Currency, null);
                if (approvedEnvelope && node.PredicateFamily == "context_set"
                    && node.PredicateFact is ("market" or "currency"))
                {
                    var op = node.ComparisonOperator switch
                    {
                        "in" => "any", "not_in" => "none", "eq" => "eq", "neq" => "ne",
                        _ => throw ScopeRejected(),
                    };
                    var codes = node.ReferenceCodes;
                    if (codes is null || codes.Length == 0 || codes.Any(string.IsNullOrWhiteSpace)
                        || (op is "eq" or "ne") && codes.Length != 1) throw ScopeRejected();
                    return new PromotionItemScopeSelector("leaf", null, node.PredicateFact, op,
                        codes, null, null, null, null);
                }
                if (node.PredicateFamily != "target")
                {
                    if (approvedEnvelope) throw ScopeRejected();
                    return null;
                }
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
                var selectorLeaf = new PromotionItemScopeSelector("leaf", null, field, leafOperator,
                    leaf.Ids.Select(x => x.ToString("D")).ToArray(), null, null, null, null);
                if (probeDynamic) storedKeys.Add(selectorLeaf, setByNode[node.NodeId].SelectionSetId);
                return selectorLeaf;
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
        var selector = Build(scopeRoot.NodeId);
        if (selector is null) throw ScopeRejected();
        if (probeDynamic)
        {
            PromotionStoredScopeSelector StoreNode(PromotionItemScopeSelector node)
            {
                PromotionSalePriceOperands? price = null;
                if (node.Field == "salePrice" && !ItemScopeResolver.TryReadSalePrice(node,
                        expectedCurrency ?? node.Currency!, out price)) throw ScopeRejected();
                return new(node.Kind, node.Operator, node.Field, node.LeafOperator,
                    storedKeys.TryGetValue(node, out var setId) ? setId : null,
                    node.Field is "market" or "currency" ? node.RefIds : null,
                    node.Children?.Select(StoreNode).ToArray(), price);
            }
            return new PersistedScope(null, groups, conditions, StoredSelector: StoreNode(selector));
        }
        return new PersistedScope(materializeForRecipients ? new PromotionItemScopeSpec("dynamic", null, selector) : null,
            groups, conditions);
    }

    // Only set identities derived from the validated campaign scope may be probed. The callback
    // runs in the same serializable confirmation transaction and never accesses another module.
    private sealed class StoredScopeProbe(PromotionDbContext context,
        IReadOnlyList<CampaignParticipationScopeGroup> groups) : IPromotionStoredScopeProbe
    {
        private readonly Guid[] allowed = groups.SelectMany(x => x.Selections ??
            Array.Empty<CampaignParticipationScopeReference>()).Select(x => x.SelectionSetId).Distinct().ToArray();

        public async Task<bool> HasIntersectionAsync(IReadOnlyList<Guid> selectionSetIds, CancellationToken token)
        {
            var ids = selectionSetIds.Distinct().ToArray();
            if (ids.Length == 0 || ids.Any(id => !allowed.Contains(id))) throw ScopeRejected();
            if (ids.Length == 1) return true; // Exact positive nonempty count already verified.
            return await context.Set<PromotionConditionMember>().AsNoTracking()
                .Where(x => ids.Contains(x.SelectionSetId)).GroupBy(x => x.ReferenceId)
                .Where(g => g.Count() == ids.Length).AnyAsync(token);
        }

        public async Task<IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>> ReadMatchesAsync(
            IReadOnlyCollection<Guid> candidateIds, CancellationToken token)
        {
            var result = new Dictionary<Guid, HashSet<Guid>>();
            foreach (var chunk in candidateIds.Where(x => x != Guid.Empty).Distinct().Chunk(200))
            {
                var matches = await context.Set<PromotionConditionMember>().AsNoTracking()
                    .Where(x => allowed.Contains(x.SelectionSetId) && chunk.Contains(x.ReferenceId))
                    .Select(x => new { x.SelectionSetId, x.ReferenceId }).ToArrayAsync(token);
                foreach (var row in matches)
                {
                    if (!result.TryGetValue(row.SelectionSetId, out var set)) result[row.SelectionSetId] = set = [];
                    set.Add(row.ReferenceId);
                }
            }
            return result.ToDictionary(x => x.Key, x => (IReadOnlySet<Guid>)x.Value);
        }
    }

    private async IAsyncEnumerable<PromotionItemScopeDirect> StreamDirectBatchesAsync(
        IReadOnlyList<CampaignParticipationScopeGroup> groups, bool intersectOffers,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        const int batchSize = 200;
        foreach (var group in groups)
        {
            var setIds = (group.Selections ?? Array.Empty<CampaignParticipationScopeReference>())
                .Select(x => x.SelectionSetId).ToArray();
            if (setIds.Length == 0) throw ScopeRejected();
            var members = db.Set<PromotionConditionMember>().AsNoTracking()
                .Where(x => setIds.Contains(x.SelectionSetId));
            var ids = intersectOffers
                ? members.GroupBy(x => x.ReferenceId).Where(g => g.Count() == setIds.Length).Select(g => g.Key)
                : members.Select(x => x.ReferenceId).Distinct();
            var batch = new List<Guid>(batchSize);
            PromotionItemScopeDirect Build(IReadOnlyList<Guid> values) => group.Kind switch
            {
                "offer_id" => new(values, null, null, null, null, null),
                "product_id" => new(null, values, null, null, null, null),
                "variant_id" => new(null, null, values, null, null, null),
                _ => throw ScopeRejected(),
            };
            await foreach (var id in ids.OrderBy(x => x).AsAsyncEnumerable().WithCancellation(token))
            {
                if (id == Guid.Empty) throw ScopeRejected();
                batch.Add(id);
                if (batch.Count != batchSize) continue;
                yield return Build(batch.ToArray());
                batch.Clear();
            }
            if (batch.Count > 0) yield return Build(batch.ToArray());
        }
    }

    private static PersistedScope AllItemsScope() => new(
        new PromotionItemScopeSpec("all", null, null), Array.Empty<CampaignParticipationScopeGroup>(),
        new CampaignParticipationConditionSummary("all_items", null));

    private static CampaignParticipationConditionSummary BuildConditionSummary(
        PromotionConditionNode root,
        IReadOnlyDictionary<Guid, PromotionConditionNode[]> childrenByParent,
        bool excluding, IReadOnlyDictionary<Guid, PromotionProductQuantityOperands>? productQuantities = null,
        IReadOnlyDictionary<Guid, PromotionSalePriceOperands>? salePrices = null,
        IReadOnlyDictionary<Guid, PromotionBundleRevisionOperands>? bundleOperands = null)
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
            var quantities = productQuantities?.GetValueOrDefault(node.NodeId);
            var bundle = bundleOperands?.GetValueOrDefault(node.NodeId);
            return new CampaignParticipationConditionNode("predicate", node.ComparisonOperator, excludes,
                node.PredicateFact, node.IncludeDescendants, quantities?.Rows.Count ?? bundle?.Keys.Count ?? node.MemberCount,
                Array.Empty<CampaignParticipationConditionNode>(), quantities,
                salePrices?.GetValueOrDefault(node.NodeId) is { } price ? PromotionSalePriceTerm.FromDomain(price) : null, bundle);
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
        if (gift.RowKind == "bundle" && gift.OfferId is { } referenceOfferId
            && gift.BundleId is { } bundleId && gift.BundleRevision is { } bundleRevision
            && references.OfferSuppliers.TryGetValue(referenceOfferId, out var referenceSeller)
            && references.Bundles.TryGetValue(new BundleRevisionKey(bundleId, bundleRevision), out var bundle)
            && BundleContainsReferenceOffer(bundle, referenceOfferId, referenceSeller))
            return bundle.SellerPartyId;
        throw ScopeRejected();
    }

    private static ContractOperationException ScopeRejected() =>
        new(PromotionErrorCodes.CampaignConfirmRejected);

    internal async Task ValidateExternalFactsAsync(CampaignContractDocument document, CancellationToken token)
    {
        // Publication/activation only: stock is not reserved and confirmation freezes valuation,
        // not an award. Mutually exclusive tiers/choices are not simultaneous quantities.
        var benefits = document.Benefits ?? [];
        var giftRows = benefits.SelectMany(b => (b.GiftItems ?? [])
            .Concat((b.Tiers ?? []).SelectMany(t => t.Gifts ?? []))).ToArray();
        var giftOfferIds = new HashSet<Guid>();
        var bundleKeys = new HashSet<BundleRevisionKey>();
        foreach (var row in giftRows) CollectGiftRow(row, giftOfferIds, bundleKeys);
        var setPriceKeys = benefits.Where(b => b.Family == "set_price" && b.SetPriceVariant == "bundle"
                && b.BundleId.HasValue && b.BundleRevision.HasValue)
            .Select(b => new BundleRevisionKey(b.BundleId!.Value, b.BundleRevision!.Value)).ToHashSet();
        bundleKeys.UnionWith(setPriceKeys);
        var definitions = bundleKeys.Count == 0
            ? new Dictionary<BundleRevisionKey, BundleDefinitionReference>()
            : await bundles.FindBundlesBatchAsync(bundleKeys.ToArray(), token)
                ?? new Dictionary<BundleRevisionKey, BundleDefinitionReference>();
        var completeUnits = new Dictionary<BundleRevisionKey, decimal>();
        foreach (var key in bundleKeys)
        {
            if (!definitions.TryGetValue(key, out var definition) || definition is null
                || definition.BundleId != key.BundleId || definition.BundleRevision != key.BundleRevision
                || !definition.IsPublishable || definition.CompositionMode != BundleCompositionMode.FixedAllOf
                || definition.Components is not { Count: > 0 }) Invalid();
            var availability = await bundles.GetBundleAvailabilityAsync(key.BundleId, key.BundleRevision, token);
            completeUnits[key] = availability is not null && availability.BundleId == key.BundleId
                && availability.BundleRevision == key.BundleRevision && availability.Exists && availability.Available
                ? availability.MaximumCompleteBundleUnits : 0m;
            if (setPriceKeys.Contains(key) && completeUnits[key] < 1m) Invalid();
        }

        var giftBundleKeys = giftRows.Where(row => row.RowKind == "bundle")
            .Select(row => new BundleRevisionKey(row.BundleId!.Value, row.BundleRevision!.Value)).Distinct().ToArray();
        await ValidateGiftBundleComponentsAsync(giftBundleKeys.Select(key => definitions[key]).ToArray(), token);
        foreach (var key in giftBundleKeys)
            foreach (var component in definitions[key].Components) giftOfferIds.Add(component.OfferId);

        var quantities = new Dictionary<Guid, decimal>();
        var facts = giftOfferIds.Count == 0 ? new Dictionary<Guid, OfferGiftEligibilityFact>()
            : await giftEligibility.GetOfferGiftEligibilityBatchAsync(giftOfferIds.ToArray(), token)
                ?? new Dictionary<Guid, OfferGiftEligibilityFact>();
        foreach (var offerId in giftOfferIds)
        {
            if (!facts.TryGetValue(offerId, out var fact) || fact is null || fact.OfferId != offerId
                || !fact.Exists || !fact.GiftCapable || !fact.EligibleForGift) Invalid();
            var availability = await giftEligibility.GetOfferGiftAvailabilityAsync(offerId, token);
            quantities[offerId] = availability is not null && availability.OfferId == offerId
                && availability.Exists && availability.GiftCapable && availability.Available
                ? availability.AvailableQuantity : 0m;
        }

        Dictionary<Guid, decimal>? Demand(IEnumerable<GiftRowInput> rows)
        {
            var demand = new Dictionary<Guid, decimal>();
            var bundleDemand = new Dictionary<BundleRevisionKey, decimal>();
            foreach (var row in rows)
            {
                if (row.RowKind == "offer" && row.OfferId is { } offerId)
                    demand[offerId] = demand.GetValueOrDefault(offerId) + row.Quantity;
                else if (row.RowKind == "bundle" && row.BundleId is { } bundleId && row.BundleRevision is { } revision)
                {
                    var key = new BundleRevisionKey(bundleId, revision);
                    bundleDemand[key] = bundleDemand.GetValueOrDefault(key) + row.Quantity;
                    foreach (var component in definitions[key].Components)
                        demand[component.OfferId] = demand.GetValueOrDefault(component.OfferId)
                            + row.Quantity * component.Quantity;
                }
            }
            return bundleDemand.Any(pair => completeUnits.GetValueOrDefault(pair.Key) < pair.Value) ? null : demand;
        }

        var mandatory = Demand(benefits.Where(b => b.Family != "gift_choice")
            .SelectMany(b => b.GiftItems ?? [])) ?? throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        foreach (var benefit in benefits)
        {
            // A receipt matches one tier; take the maximum demand per Offer after expanding
            // each tier's complete bundle components, rather than adding alternatives.
            var maximum = new Dictionary<Guid, decimal>();
            foreach (var tier in benefit.Tiers ?? [])
            {
                var tierDemand = Demand(tier.Gifts ?? []);
                if (tierDemand is null) Invalid();
                foreach (var pair in tierDemand!)
                    maximum[pair.Key] = Math.Max(maximum.GetValueOrDefault(pair.Key), pair.Value);
            }
            foreach (var pair in maximum)
                mandatory[pair.Key] = mandatory.GetValueOrDefault(pair.Key) + pair.Value;
        }
        if (mandatory.Any(pair => quantities.GetValueOrDefault(pair.Key) < pair.Value)) Invalid();

        // Check availability of at least one entire candidate per choice. This is only
        // lifecycle validation; the actual chosen row must be revalidated at fulfillment.
        foreach (var choice in benefits.Where(b => b.Family == "gift_choice"))
        {
            if (!(choice.GiftItems ?? []).Any(row => Demand([row]) is { } demand
                && demand.All(pair => quantities.GetValueOrDefault(pair.Key)
                    >= mandatory.GetValueOrDefault(pair.Key) + pair.Value))) Invalid();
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
        CancellationToken token, bool verifyFingerprint = false, string? verifiedScopeMaterial = null,
        string? semanticScopeMaterial = null, Action<string>? captureSemanticFingerprint = null)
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
            var scopeMaterial = verifiedScopeMaterial ?? await BuildScopeMaterialAsync(revision.CampaignId, token);
            var current = CampaignContractFingerprint.Compute(scopeMaterial, revision, benefits, giftItems,
                targetItems, comboItems, shippingMethods, tiers, tierComponents, tierGifts, plans, allocations,
                valuations, limits, benefitCaps, tierCaps, funderLimits);
            if (!string.Equals(current, revision.TermsFingerprint, StringComparison.Ordinal))
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        if (semanticScopeMaterial is not null && captureSemanticFingerprint is not null)
            captureSemanticFingerprint(CampaignContractFingerprint.Compute(semanticScopeMaterial, revision, benefits,
                giftItems, targetItems, comboItems, shippingMethods, tiers, tierComponents, tierGifts, plans,
                allocations, valuations, limits, benefitCaps, tierCaps, funderLimits, semanticComparison: true));
        return BuildDocument(revision.Currency, revision.ParticipationDeadline, benefits, giftItems, targetItems,
            comboItems, shippingMethods, tiers, tierComponents, tierGifts, plans, allocations, limits,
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

    private async Task<string> BuildScopeMaterialAsync(Guid campaignId, CancellationToken token,
        EligibilityRuleShape? ruleShape = null)
    {
        if (ruleShape is not null && ruleShape.CampaignId != campaignId) throw ScopeRejected();
        var tree = await db.Set<CampaignCustomerTargetTree>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId, token);
        var customerSets = await db.Set<CampaignCustomerSelectionSet>().AsNoTracking()
            .Where(x => x.CampaignId == campaignId)
            .OrderBy(x => x.Side).ThenBy(x => x.CriterionId).ThenBy(x => x.SelectionSetId)
            .ToArrayAsync(token);
        var rules = ruleShape?.TypedRules ?? await db.Promotions.AsNoTracking()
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
        // New typed operands extend the fingerprint only when present. Old canonical material
        // remains byte-identical, including legacy aggregate conditions and frozen F05 history.
        var productQuantities = await ReadProductQuantityOperandsAsync(nodes.Where(n =>
            n.PredicateFamily == PromotionConditionNode.ProductQuantityFamily).ToArray(), token);
        foreach (var entry in productQuantities.OrderBy(x => x.Key))
            foreach (var row in entry.Value.Rows.OrderBy(x => x.ProductId))
                b.Append("pq1|").Append(Id(entry.Key)).Append('|').Append(Id(row.ProductId))
                    .Append('|').Append(Int(row.RequiredQuantity)).Append('\n');
        foreach (var n in nodes.Where(n => n.PredicateFamily == PromotionConditionNode.SalePriceFamily).OrderBy(n => n.NodeId))
        {
            var price = ReadSalePriceOperands(n, null);
            b.Append("sp1|").Append(Id(n.NodeId)).Append('|').Append(price.Operator).Append('|')
                .Append(Dec(price.Threshold)).Append('|').Append(Dec(price.UpperThreshold)).Append('|')
                .Append(price.Currency).Append('\n');
        }
        foreach (var n in nodes.Where(n => n.PredicateFamily == PromotionConditionNode.BundleRevisionFamily).OrderBy(n => n.NodeId))
            foreach (var code in PromotionBundleRevisionOperands.FromCodes(n.ReferenceCodes).ToCodes())
                b.Append("bk1|").Append(Id(n.NodeId)).Append('|').Append(code).Append('\n');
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
            benefits.Add(raw with
            {
                GiftItems = gifts, SetPriceTargets = targets, CombinationItems = combos,
                ShippingMethods = shipping, Tiers = tiers, Caps = caps,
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
        CampaignLimits? limits, CampaignBenefitCap[] benefitCaps,
        CampaignTierCap[] tierCaps, CampaignFunderLimit[] funderLimits)
    {
        var benefitRows = new List<BenefitInput>();
        foreach (var b in benefits)
        {
            var bGifts = giftItems.Where(x => x.BenefitId == b.BenefitId).OrderBy(x => x.RowOrder)
                .Select(x => new GiftRowInput(x.GiftItemId, x.RowKind, x.OfferId, x.BundleId, x.BundleRevision,
                    x.Quantity)).ToArray();
            var bTargets = targetItems.Where(x => x.BenefitId == b.BenefitId).OrderBy(x => x.TargetOrder)
                .Select(x => new SetPriceTargetInput(x.TargetId, x.OfferId, x.SpecialPriceMinor, x.Currency,
                    x.TargetKind, x.BundleId, x.BundleRevision))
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
                .Select(x => new BenefitCapInput(x.BenefitId, x.Unit, x.CapAmount, x.QuantityAmount, x.QuantityPrecision)).ToArray();
            benefitRows.Add(new BenefitInput(b.BenefitId, b.Form, b.Family, b.TierBasis, b.TierMode,
                b.QuantityPrecision, b.ReceiptMode, b.RepeatStep, b.RepeatCap, b.PercentageBps, b.AmountMinor,
                b.FixedMode, b.SetPriceVariant, b.BundleId, b.BundleRevision, b.BundleCompositionMode,
                b.ChooseNCount, b.BundlePriceMinor, b.ChooseCount, b.ShippingDiscountKind,
                b.ShippingMethodScope, b.ShippingPercentageBps, b.ShippingAmountMinor, b.CreditVersion,
                b.CreditKind, b.CreditPercentageBps, b.CreditAmountMinor, b.CreditExpiryKind,
                b.CreditExpiryDays, b.LoyaltyVersion, b.LoyaltyAwardMode, b.LoyaltyFixedPoints,
                b.LoyaltyIncrementMinor, b.LoyaltyPointsPerIncrement, bGifts, bTargets, bCombos, bShipping,
                bTiers, bCaps, b.SetPriceScopeMode, b.SetPriceScopeBinding));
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

    private async Task<IReadOnlyList<CampaignGiftCommitmentView>> ReadGiftCommitmentsAsync(Guid revisionId,
        CancellationToken token)
    {
        var headers = await db.Set<CampaignGiftCommitment>().AsNoTracking()
            .Where(row => row.RevisionId == revisionId).OrderBy(row => row.CommitmentId).ToArrayAsync(token);
        var agreements = await db.Set<CampaignGiftReplacementAgreement>().AsNoTracking()
            .Where(row => row.RevisionId == revisionId).OrderBy(row => row.AgreementId).ToArrayAsync(token);
        if (headers.Length == 0 && agreements.Length == 0) return [];
        var shares = await db.Set<CampaignGiftCommitmentShare>().AsNoTracking()
            .Where(row => row.RevisionId == revisionId).OrderBy(row => row.AllocationOrder).ToArrayAsync(token);
        var agreementShares = await db.Set<CampaignGiftReplacementShare>().AsNoTracking()
            .Where(row => row.RevisionId == revisionId).OrderBy(row => row.AllocationOrder).ToArrayAsync(token);
        var grouped = shares.ToLookup(row => row.CommitmentId);
        var agreementGrouped = agreementShares.ToLookup(row => row.AgreementId);
        // Approved seller-specific agreements replace the baseline obligation for their exact gift
        // row only; the immutable baseline stays untouched and effective rows are never summed.
        var replacedGiftItems = agreements.Where(x => x.GiftItemId is not null)
            .Select(x => x.GiftItemId!.Value).ToHashSet();
        var replacedTierGifts = agreements.Where(x => x.TierGiftId is not null)
            .Select(x => x.TierGiftId!.Value).ToHashSet();
        var views = new List<CampaignGiftCommitmentView>();
        foreach (var row in headers)
        {
            if ((row.GiftItemId is { } giftItemId && replacedGiftItems.Contains(giftItemId))
                || (row.TierGiftId is { } tierGiftId && replacedTierGifts.Contains(tierGiftId)))
                continue;
            views.Add(new CampaignGiftCommitmentView(row.CommitmentId, row.RevisionId,
                row.BenefitId, row.GiftItemId, row.TierGiftId, row.RowKind, row.ReferenceOfferId, row.BundleId,
                row.BundleRevision, row.Quantity, row.SupplierPartyId, row.Authority, row.PlanId, row.Market,
                // Legacy records were produced by the former fixed 0/2-scale writer, before this field.
                row.Currency, row.CurrencyDecimalPlaces ?? (row.Currency is "IRR" or "JPY" or "KRW" ? 0 : 2),
                row.SalesChannel, row.PriceId, row.UnitPriceMinor.ToString(CultureInfo.InvariantCulture),
                row.TotalMinor.ToString(CultureInfo.InvariantCulture), row.CustomerChargeMinor.ToString(CultureInfo.InvariantCulture),
                row.CommittedAt, grouped[row.CommitmentId].Select(share => new CampaignGiftCommitmentShareView(
                    share.AllocationId, share.PartyType, share.PartyId, share.ShareBps,
                    share.ShareAmountMinor.ToString(CultureInfo.InvariantCulture))).ToArray()));
        }
        foreach (var agreement in agreements)
        {
            views.Add(new CampaignGiftCommitmentView(agreement.AgreementId, agreement.RevisionId,
                agreement.BenefitId, agreement.GiftItemId, agreement.TierGiftId, agreement.RowKind,
                agreement.ReferenceOfferId, agreement.BundleId, agreement.BundleRevision, agreement.Quantity,
                agreement.SellerPartyId, agreement.Authority, agreement.PlanId, agreement.Market,
                agreement.Currency, agreement.CurrencyDecimalPlaces, agreement.SalesChannel, agreement.PriceId,
                agreement.UnitPriceMinor.ToString(CultureInfo.InvariantCulture),
                agreement.TotalMinor.ToString(CultureInfo.InvariantCulture),
                agreement.CustomerChargeMinor.ToString(CultureInfo.InvariantCulture), agreement.ApprovedAt,
                agreementGrouped[agreement.AgreementId].Select(share => new CampaignGiftCommitmentShareView(
                    share.AllocationId, share.PartyType, share.PartyId, share.ShareBps,
                    share.ShareAmountMinor.ToString(CultureInfo.InvariantCulture))).ToArray()));
        }
        return views.OrderBy(x => x.CommitmentId).ToArray();
    }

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
            revision.WithdrawnAt, revision.SupersededAt, document, publish.ToArray(), activation.ToArray(),
            ReadLocalizedNames(revision.LocalizedNamesJson), revision.Description,
            revision.CombinableWithCampaigns, null, revision.AllowSellerGiftReplacement);
    }

    private async Task<string?> CanonicalLocalizedNamesAsync(IReadOnlyDictionary<string, string>? names,
        CancellationToken token)
    {
        if (names is null || names.Count == 0) return null;
        if (names.Count > 32) Invalid();
        // Locale identity is validated against the canonical Localization registry, not merely the
        // charset: unknown keys are rejected so a name can never attach to a language that is not real.
        // The caller's validated key shape is preserved on write, so client round-trips stay byte-stable.
        var registry = await languages.ListAsync(token);
        if (registry.Count == 0) Invalid();
        var canonical = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (rawKey, rawValue) in names)
        {
            var key = (rawKey ?? "").Trim();
            if (!IsContractKey(key) || !IsRegistryKey(key, registry)) Invalid();
            var value = (rawValue ?? "").Trim();
            if (value.Length > 200) Invalid();
            if (value.Length == 0) continue;
            canonical[key] = value;
        }
        if (canonical.Count == 0) return null;
        return System.Text.Json.JsonSerializer.Serialize(canonical, LocalizedNamesJsonOptions);
    }

    private static bool IsContractKey(string key) =>
        key.Length is >= 1 and <= 32 && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    // Accepts a registry row's id/code/culture/url-prefix plus the legacy "lang-<subtag>" alias form
    // the approved preview writes. Inactive rows remain valid identities (see ILanguageLookup) so a
    // deactivated language never makes an existing campaign unsaveable.
    private static bool IsRegistryKey(string key, IReadOnlyList<LanguageLookupSnapshot> registry)
    {
        var subtag = key.StartsWith("lang-", StringComparison.Ordinal) ? key["lang-".Length..] : null;
        foreach (var row in registry)
        {
            if (string.Equals(key, row.LanguageId.ToString("D"), StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, row.Code, StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, row.Culture, StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, row.UrlPrefix, StringComparison.OrdinalIgnoreCase))
                return true;
            if (subtag is not null
                && (string.Equals(PrimarySubtag(row.Code), subtag, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(PrimarySubtag(row.Culture), subtag, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(row.UrlPrefix, subtag, StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        return false;
    }

    private static string PrimarySubtag(string value)
    {
        var cut = value.IndexOfAny(['-', '_']);
        return cut < 0 ? value : value[..cut];
    }

    private static readonly System.Text.Json.JsonSerializerOptions LocalizedNamesJsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static IReadOnlyDictionary<string, string>? ReadLocalizedNames(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var parsed = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            return parsed is { Count: > 0 } ? new SortedDictionary<string, string>(parsed, StringComparer.Ordinal) : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static FundingPlanInput? EffectivePlan(CampaignContractDocument document, Guid benefitId) =>
        document.FundingPlans.FirstOrDefault(x => x.PlanScope == "benefit_override" && x.BenefitId == benefitId)
        ?? document.FundingPlans.FirstOrDefault(x => x.PlanScope == "campaign_default");

    private async Task<(List<CampaignGiftCommitment>, List<CampaignGiftCommitmentShare>)> PrepareGiftCommitmentsAsync(
        CampaignContractRevision revision, CommercialCampaign campaign, CampaignContractDocument document,
        ResolvedReferences references, DateTimeOffset now, CancellationToken token)
    {
        var headers = new List<CampaignGiftCommitment>();
        var shares = new List<CampaignGiftCommitmentShare>();
        var rows = new List<GiftCommitmentRow>();
        foreach (var benefit in document.Benefits)
        {
            var plan = EffectivePlan(document, benefit.BenefitId) ?? throw ConfirmRejected();
            var authority = CampaignContractRules.ExpectedGiftOfferAuthority(plan.Allocations ?? []);
            foreach (var row in benefit.GiftItems)
                rows.Add(new GiftCommitmentRow(benefit, plan, authority, row, false));
            foreach (var tier in benefit.Tiers)
                foreach (var row in tier.Gifts)
                    rows.Add(new GiftCommitmentRow(benefit, plan, authority, row, true));
        }
        if (rows.Count == 0) return (headers, shares);

        var market = (revision.Market ?? campaign.Market ?? "").Trim();
        if (market.Length == 0) throw ConfirmRejected();
        var currency = (revision.Currency ?? "").Trim().ToUpperInvariant();
        if (!string.Equals(currency, (document.Currency ?? "").Trim().ToUpperInvariant(), StringComparison.Ordinal))
            throw ConfirmRejected();

        // Read the active scale from the Pricing-owned registry, never locale/ISO guesses.
        var decimalPlaces = await ReadActiveCurrencyScaleAsync(currency, token) ?? throw ConfirmRejected();

        var quotes = new Dictionary<Guid, PriceQuote>();
        var byChannel = new Dictionary<SalesChannel, SortedSet<Guid>>();
        foreach (var row in rows)
        {
            if (row.Row.OfferId is not { } offerId || offerId == Guid.Empty
                || !references.GiftReferenceOffers.TryGetValue(offerId, out var offerRef) || offerRef is null)
                throw ConfirmRejected();
            if (!byChannel.TryGetValue(offerRef.Channel, out var offerIds))
                byChannel[offerRef.Channel] = offerIds = new SortedSet<Guid>();
            offerIds.Add(offerId);
        }
        foreach (var (channel, offerIds) in byChannel)
        {
            var resolved = await prices.ResolvePricesBatchAsync(offerIds.ToArray(), market, channel, currency,
                now, token);
            if (resolved is null) throw ConfirmRejected();
            foreach (var offerId in offerIds)
            {
                if (!resolved.TryGetValue(offerId, out var quote) || quote is null
                    || quote.OfferId != offerId || quote.PriceId == Guid.Empty || quote.Channel != channel
                    || !string.Equals((quote.Market ?? "").Trim(), market, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals((quote.Currency ?? "").Trim().ToUpperInvariant(), currency,
                        StringComparison.Ordinal)
                    || quote.Amount <= 0m || !quote.IsAuthored)
                    throw ConfirmRejected();
                quotes[offerId] = quote;
            }
        }

        foreach (var row in rows)
        {
            var offerId = row.Row.OfferId ?? throw ConfirmRejected();
            if (!quotes.TryGetValue(offerId, out var quote)
                || !references.GiftReferenceOffers.TryGetValue(offerId, out var offerRef))
                throw ConfirmRejected();
            var supplier = ResolveGiftSupplier(row.Row, references);
            var unitMinor = ToMinorUnits(quote.Amount, decimalPlaces);
            long totalMinor;
            long[] amounts;
            try
            {
                totalMinor = CampaignContractRules.ComputeAuthorizedGiftValueMinor(unitMinor, row.Row.Quantity,
                    "per_unit");
                var allocations = row.Plan.Allocations ?? [];
                if (allocations.Count == 0) throw ConfirmRejected();
                amounts = CampaignContractRules.AllocateShares(totalMinor,
                    allocations.Select(a => (int?)(a.ShareBps ?? 10000)).ToArray());
            }
            catch (ContractOperationException)
            {
                throw ConfirmRejected();
            }
            var commitmentId = ids.NewId();
            headers.Add(CampaignGiftCommitment.Create(commitmentId, revision.RevisionId, row.Benefit.BenefitId,
                row.IsTier ? null : row.Row.RowId, row.IsTier ? (Guid?)row.Row.RowId : null, row.Row.RowKind,
                offerId, row.Row.BundleId, row.Row.BundleRevision, row.Row.Quantity, supplier, row.Authority,
                row.Plan.PlanId, market, currency, (int)offerRef.Channel, quote.PriceId, unitMinor, totalMinor,
                now, decimalPlaces));
            var planAllocations = row.Plan.Allocations ?? [];
            for (var index = 0; index < planAllocations.Count; index++)
            {
                var allocation = planAllocations[index];
                shares.Add(CampaignGiftCommitmentShare.Create(ids.NewId(), commitmentId, revision.RevisionId,
                    allocation.AllocationId, index, allocation.PartyType, allocation.PartyId,
                    allocation.ShareBps ?? 10000, amounts[index]));
            }
        }
        return (headers, shares);
    }

    private async Task<int?> ReadActiveCurrencyScaleAsync(string currency, CancellationToken token)
    {
        if (currencyReferences is null) return null;
        var configured = await currencyReferences.ListActiveAsync(token);
        var matched = configured.Where(row => string.Equals(row.Code, currency, StringComparison.Ordinal)).ToArray();
        return matched.Length == 1 && matched[0].DecimalPlaces is >= 0 and <= 4
            ? matched[0].DecimalPlaces : null;
    }

    private static long ToMinorUnits(decimal amount, int decimalPlaces)
    {
        if (amount <= 0m || decimalPlaces is < 0 or > 4) throw ConfirmRejected();
        try
        {
            var minor = amount;
            for (var place = 0; place < decimalPlaces; place++) minor *= 10m;
            if (minor <= 0m || minor > long.MaxValue || minor != decimal.Truncate(minor))
                throw ConfirmRejected();
            return (long)minor;
        }
        catch (OverflowException)
        {
            throw ConfirmRejected();
        }
    }

    private static Guid ResolveGiftSupplier(GiftRowInput row, ResolvedReferences references)
    {
        if (row.RowKind == "offer" && row.OfferId is { } offerId
            && references.OfferSuppliers.TryGetValue(offerId, out var offerSupplier)
            && offerSupplier != Guid.Empty)
            return offerSupplier;
        if (row.RowKind == "bundle" && row.OfferId is { } referenceOfferId
            && row.BundleId is { } bundleId && row.BundleRevision is { } bundleRevision
            && references.OfferSuppliers.TryGetValue(referenceOfferId, out var referenceSeller)
            && references.Bundles.TryGetValue(new BundleRevisionKey(bundleId, bundleRevision), out var bundle)
            && BundleContainsReferenceOffer(bundle, referenceOfferId, referenceSeller))
            return bundle.SellerPartyId;
        Invalid();
        return Guid.Empty;
    }

    private static void ValidateGiftOfferAuthority(PromotionCampaignScope scope, Guid? campaignSellerPartyId,
        CampaignContractDocument document, ResolvedReferences references,
        CampaignContractDocument? previousDocument, IReadOnlyDictionary<Guid, Guid>? previousGiftSuppliers)
    {
        foreach (var benefit in document.Benefits ?? [])
        {
            var plan = EffectivePlan(document, benefit.BenefitId) ?? throw new ContractOperationException(
                PromotionErrorCodes.CampaignValidation);
            var authority = CampaignContractRules.ExpectedGiftOfferAuthority(plan.Allocations ?? []);
            var previousBenefit = previousDocument?.Benefits?.FirstOrDefault(x => x.BenefitId == benefit.BenefitId);
            var previousPlan = previousDocument is null || previousBenefit is null ? null
                : EffectivePlan(previousDocument, benefit.BenefitId);
            var previousRows = previousBenefit is null ? null : GiftRowsOf(previousBenefit);
            foreach (var row in benefit.GiftItems ?? [])
                ValidateGiftRowAuthority(scope, campaignSellerPartyId, authority, row, tierId: null,
                    ResolveGiftSupplier(row, references), previousPlan, plan, previousRows, previousGiftSuppliers);
            foreach (var tier in benefit.Tiers ?? [])
                foreach (var row in tier.Gifts ?? [])
                    ValidateGiftRowAuthority(scope, campaignSellerPartyId, authority, row, tier.TierId,
                        ResolveGiftSupplier(row, references), previousPlan, plan, previousRows,
                        previousGiftSuppliers);
        }

        // Check every prior benefit, not just benefits the caller retained in the submitted document.
        // Removing an entire benefit must not bypass the same authority check as removing its gift row.
        if (previousDocument is null) return;
        var currentBenefits = (document.Benefits ?? []).ToDictionary(x => x.BenefitId);
        foreach (var previousBenefit in previousDocument.Benefits ?? [])
        {
            var previousRows = GiftRowsOf(previousBenefit);
            if (previousRows.Count == 0) continue;
            var previousPlan = EffectivePlan(previousDocument, previousBenefit.BenefitId)
                ?? throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            var previousAuthority = CampaignContractRules.ExpectedGiftOfferAuthority(
                previousPlan.Allocations ?? []);
            var currentRows = currentBenefits.TryGetValue(previousBenefit.BenefitId, out var currentBenefit)
                ? GiftRowsOf(currentBenefit) : new Dictionary<Guid, PreviousGiftRow>();
            foreach (var previousEntry in previousRows.Values)
            {
                // Moving a row between ordinary/tier locations or tiers is a change of that row,
                // never preservation of its previous authorization.
                if (currentRows.TryGetValue(previousEntry.Row.RowId, out var currentEntry)
                    && currentEntry.TierId == previousEntry.TierId
                    && SameGiftRow(previousEntry.Row, currentEntry.Row))
                    continue;
                var previousAuthorized = previousAuthority == "marketplace"
                    ? scope.CallerSellerId is null
                    : scope.CallerSellerId is { } caller
                        ? caller == campaignSellerPartyId
                        : campaignSellerPartyId is null;
                if (!previousAuthorized) Invalid();
            }
        }
    }

    private static void ValidateGiftRowAuthority(PromotionCampaignScope scope, Guid? campaignSellerPartyId,
        string authority, GiftRowInput row, Guid? tierId, Guid supplier, FundingPlanInput? previousPlan,
        FundingPlanInput plan, IReadOnlyDictionary<Guid, PreviousGiftRow>? previousRows,
        IReadOnlyDictionary<Guid, Guid>? previousGiftSuppliers)
    {
        var authorized = authority == "marketplace"
            ? scope.CallerSellerId is null
            : scope.CallerSellerId is { } caller
                ? caller == supplier && supplier == campaignSellerPartyId
                : campaignSellerPartyId is null;
        if (authorized) return;
        var preserved = previousPlan is not null && SameFundingTerms(previousPlan, plan)
            && previousRows is not null && previousRows.TryGetValue(row.RowId, out var previousRow)
            && previousRow.TierId == tierId && SameGiftRow(previousRow.Row, row);
        if (preserved)
            preserved = previousGiftSuppliers is not null
                && previousGiftSuppliers.TryGetValue(row.RowId, out var storedSupplier)
                && storedSupplier == supplier
                && (authority != "supplier" || supplier == campaignSellerPartyId
                    || campaignSellerPartyId is null);
        if (!preserved) Invalid();
    }

    private sealed record PreviousGiftRow(GiftRowInput Row, Guid? TierId);

    private static Dictionary<Guid, PreviousGiftRow> GiftRowsOf(BenefitInput benefit)
    {
        var rows = new Dictionary<Guid, PreviousGiftRow>();
        foreach (var row in benefit.GiftItems ?? []) rows[row.RowId] = new PreviousGiftRow(row, null);
        foreach (var tier in benefit.Tiers ?? [])
            foreach (var row in tier.Gifts ?? [])
                rows[row.RowId] = new PreviousGiftRow(row, tier.TierId);
        return rows;
    }

    private static bool SameGiftRow(GiftRowInput left, GiftRowInput right) =>
        left.RowId == right.RowId
        && string.Equals(left.RowKind, right.RowKind, StringComparison.Ordinal)
        && left.OfferId == right.OfferId && left.BundleId == right.BundleId
        && left.BundleRevision == right.BundleRevision && left.Quantity == right.Quantity;

    private static bool SameFundingTerms(FundingPlanInput left, FundingPlanInput right) =>
        string.Equals(left.Mode, right.Mode, StringComparison.Ordinal)
        && string.Equals(FundingTermsKey(left), FundingTermsKey(right), StringComparison.Ordinal);

    private static string FundingTermsKey(FundingPlanInput plan) =>
        plan.Mode + "|" + string.Join(";", (plan.Allocations ?? [])
            .Select(allocation => allocation.PartyType + ":"
                + (allocation.PartyId?.ToString("D") ?? "-") + ":"
                + (allocation.ShareBps ?? 10000).ToString(CultureInfo.InvariantCulture))
            .OrderBy(value => value, StringComparer.Ordinal));

    private static void ValidateBundleReferenceSeller(GiftRowInput row,
        IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference> bundles,
        IReadOnlyDictionary<Guid, Guid> offerSuppliers)
    {
        if (row.RowKind != "bundle") return;
        if (row.OfferId is not { } referenceOfferId || row.BundleId is not { } bundleId
            || row.BundleRevision is not { } bundleRevision
            || !bundles.TryGetValue(new BundleRevisionKey(bundleId, bundleRevision), out var bundle)
            || !offerSuppliers.TryGetValue(referenceOfferId, out var referenceSeller)
            || !BundleContainsReferenceOffer(bundle, referenceOfferId, referenceSeller))
            Invalid();
    }

    private static bool BundleContainsReferenceOffer(BundleDefinitionReference bundle, Guid referenceOfferId,
        Guid referenceSeller) =>
        bundle.SellerPartyId == referenceSeller
        && bundle.Components is { } components
        && components.Any(component => component.OfferId == referenceOfferId
            && component.Quantity > 0m && component.SellerPartyId == referenceSeller);

    private static void CollectGiftReferenceRow(GiftRowInput row, HashSet<Guid> offerIds,
        HashSet<BundleRevisionKey> bundleKeys)
    {
        if (row.OfferId is { } offerId) offerIds.Add(offerId);
        if (row.RowKind == "bundle" && row.BundleId is { } bundleId
            && row.BundleRevision is { } bundleRevision)
            bundleKeys.Add(new BundleRevisionKey(bundleId, bundleRevision));
    }

    private static void CollectGiftRow(GiftRowInput row, HashSet<Guid> offerIds,
        HashSet<BundleRevisionKey> bundleKeys)
    {
        if (row.RowKind == "offer" && row.OfferId is { } offerId) offerIds.Add(offerId);
        else if (row.RowKind == "bundle" && row.BundleId is { } bundleId
            && row.BundleRevision is { } bundleRevision)
            bundleKeys.Add(new BundleRevisionKey(bundleId, bundleRevision));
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
        if (scope.CampaignId == Guid.Empty || scope.CallerSellerId == Guid.Empty
            || scope.OwnerSellerId == Guid.Empty) Invalid();
        var ownerSellerId = scope.EffectiveOwnerSellerId;
        IQueryable<CommercialCampaign> query = db.Set<CommercialCampaign>();
        if (!tracked) query = query.AsNoTracking();
        return await query.SingleOrDefaultAsync(x => x.CampaignId == scope.CampaignId
            && (ownerSellerId == null || x.SellerPartyId == ownerSellerId), token)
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

    private static ContractOperationException ConfirmRejected() =>
        new(PromotionErrorCodes.CampaignConfirmRejected);
}
