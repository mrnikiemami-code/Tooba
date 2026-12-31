using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Infrastructure.Directories;

// S13 composes the SAME S12 request-local pipeline; neither a nested handler nor an independent cart read.
// All diagnostic math is performed before FinalizeCartAsync; stale candidates are discarded.
internal sealed class CampaignRewardBatchReader(CampaignCartEligibilityReader eligibility,
    CampaignRewardSnapshotReader rewards, CampaignRewardFactsReader factsReader,
    CampaignRewardEvaluationSettings settings, CampaignRewardSetPriceProofReader? setPriceProofReader = null,
    CampaignRewardEconomicBundleProofReader? economicBundleProofReader = null,
    IPromotionCouponReferenceReader? protectedReferences = null) : ICampaignRewardBatchReader, ICampaignRewardGiftChoiceBatchReader, ICampaignFullRewardBatchReader
{
    public Task<CampaignRewardBatchPreparation> ReadAsync(Guid cartId, Guid? authenticatedUserId,
        string? guestSecret, CampaignSelectedPaymentMethod? selectedPayment, CancellationToken token) =>
        ReadCoreAsync(cartId, authenticatedUserId, guestSecret, selectedPayment, null, token);

    public Task<CampaignRewardBatchPreparation> ReadWithGiftChoiceAsync(Guid cartId, Guid? authenticatedUserId,
        string? guestSecret, CampaignSelectedPaymentMethod? selectedPayment, CampaignRewardGiftChoiceRequest request,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        // Snapshot the bounded selection input before awaiting any owner reads. A malformed
        // or multiple-row input is represented as explicitly invalid, never truncated to one.
        var selection = request.Selections is { Count: <= 1 } rows
            ? Array.AsReadOnly(rows.ToArray())
            : Array.AsReadOnly(new[] { new CampaignRewardGiftChoiceSelection(Guid.Empty, Guid.Empty),
                new CampaignRewardGiftChoiceSelection(Guid.Empty, Guid.Empty) });
        return ReadCoreAsync(cartId, authenticatedUserId, guestSecret, selectedPayment,
            request with { Selections = selection }, token);
    }

    public Task<CampaignRewardBatchPreparation> ReadCompleteAsync(Guid cartId, int expectedCartVersion,
        Guid? authenticatedUserId, string? guestSecret, CampaignSelectedPaymentMethod? selectedPayment,
        IReadOnlyList<CheckoutGiftSelection>? selections, CancellationToken token,
        long? shippingSelectionRevision = null, Guid? protectedCouponReference = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expectedCartVersion);
        return ReadCoreAsync(cartId, authenticatedUserId, guestSecret, selectedPayment, null, token,
            expectedCartVersion, selections, shippingSelectionRevision, protectedCouponReference);
    }

    // Only an authenticated internal caller which has read the exact durable binding
    // via PromotionCouponAdmissionStore may use this targeted path. The full interface
    // resolves opaque references independently; never discover unrelated auto campaigns.
    internal Task<CampaignRewardBatchPreparation> ReadProtectedCompleteAsync(Guid cartId, int expectedCartVersion,
        Guid authenticatedUserId, CampaignSelectedPaymentMethod? selectedPayment,
        IReadOnlyList<CheckoutGiftSelection>? selections, CampaignCouponBinding verifiedBinding,
        CancellationToken token, long? shippingSelectionRevision = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expectedCartVersion);
        ArgumentNullException.ThrowIfNull(verifiedBinding);
        return ReadCoreAsync(cartId, authenticatedUserId, null, selectedPayment, null, token,
            expectedCartVersion, selections, shippingSelectionRevision, verifiedBinding.Reference, verifiedBinding);
    }

    // Fresh accepted-plan preparation shares the reserve invocation's work/byte budget.
    // It does not evaluate a second time or use an unverified caller coupon binding.
    internal Task<CampaignRewardBatchPreparation> ReadAcceptedCompleteAsync(Guid cartId, int cartVersion,
        Guid actor, CampaignSelectedPaymentMethod? payment, IReadOnlyList<CheckoutGiftSelection> selections,
        long? shippingRevision, Guid? couponReference, CampaignRewardWorkBudget budget, CancellationToken token) =>
        ReadCoreAsync(cartId, actor, null, payment, null, token, cartVersion, selections,
            shippingRevision, couponReference, sharedBudget: budget);

    // Quote needs the verified paid basis even for a complete negative partition.
    internal Task<CampaignRewardBatchPreparation> ReadQuoteCompleteAsync(Guid cartId, int cartVersion,
        Guid actor, CampaignSelectedPaymentMethod? payment, IReadOnlyList<CheckoutGiftSelection> selections,
        long? shippingRevision, Guid? couponReference, CampaignRewardWorkBudget budget, CancellationToken token) =>
        ReadCoreAsync(cartId, actor, null, payment, null, token, cartVersion, selections,
            shippingRevision, couponReference, sharedBudget: budget, prepareEmptyQuoteBasis: true);

    private async Task<CampaignRewardBatchPreparation> ReadCoreAsync(Guid cartId, Guid? authenticatedUserId,
        string? guestSecret, CampaignSelectedPaymentMethod? selectedPayment, CampaignRewardGiftChoiceRequest? request,
        CancellationToken token, int? expectedCartVersion = null, IReadOnlyList<CheckoutGiftSelection>? selections = null,
        long? shippingSelectionRevision = null, Guid? protectedCouponReference = null,
        CampaignCouponBinding? coupon = null, CampaignRewardWorkBudget? sharedBudget = null,
        bool prepareEmptyQuoteBasis = false)
    {
        var budget = sharedBudget ?? new CampaignRewardWorkBudget(settings);
        CampaignFullGiftChoices? fullChoices = null;
        string? selectionError = null;
        bool resolveReference = protectedCouponReference.HasValue && coupon is null;
        if (expectedCartVersion.HasValue)
        {
            try
            {
                if (!CampaignFullGiftChoices.TryCreate(selections, budget, token, out fullChoices))
                    selectionError = "COMPOSITION_CHOICE_UNAVAILABLE";
            }
            catch (CampaignRewardResourceLimitException) { selectionError = CampaignRewardResourceLimitException.Code; }
            if (selectionError is null && resolveReference && protectedCouponReference is Guid reference
                && authenticatedUserId is Guid buyer && guestSecret is null && protectedReferences is not null)
            {
                try { coupon = await protectedReferences.ReadAsync(buyer, cartId, expectedCartVersion.Value, reference, budget, token); }
                catch (CampaignCompositionBudgetExceededException) { selectionError = CampaignRewardResourceLimitException.Code; }
            }
            if (selectionError is null && (protectedCouponReference.HasValue || coupon is not null)
                && (coupon is null || coupon.Reference == Guid.Empty || coupon.Reference != protectedCouponReference
                    || coupon.TokenId == Guid.Empty || coupon.RevisionId == Guid.Empty || coupon.CampaignId == Guid.Empty
                    || coupon.CartId != cartId || coupon.CartVersion != expectedCartVersion || guestSecret is not null
                    || authenticatedUserId is null || coupon.Subject is not { ActorUserId: Guid actor, CustomerId: Guid customer, GuestBinding: null }
                    || actor != authenticatedUserId || customer == Guid.Empty))
                selectionError = "COMPOSITION_COUPON_UNPROVED";
            if (selectionError is null && shippingSelectionRevision is <= 0) selectionError = "COMPOSITION_SELECTION_UNPROVED";
        }
        bool invalidChoice = request is not null && !ValidChoiceRequest(request);
        var prepared = await eligibility.PrepareCartAsync(cartId, authenticatedUserId, guestSecret, token, selectedPayment, budget,
            invalidChoice ? null : coupon?.RevisionId ?? request?.RevisionId, invalidChoice || selectionError is not null, expectedCartVersion,
            shippingSelectionRevision);
        if (selectionError is null && coupon is not null
            && (!CampaignEconomicScopeAuthority.Matches(coupon.Scope, prepared.Context, prepared.Store)
                || prepared.Cart.Market != coupon.Scope.Market || prepared.Cart.CustomerUserId != authenticatedUserId
                || coupon.ValidFrom > prepared.At || coupon.ValidUntil <= prepared.At))
            selectionError = "COMPOSITION_COUPON_UNPROVED";
        if (selectionError is not null || expectedCartVersion is int version && prepared.Cart.Version != version)
        {
            var verifiedScope = await eligibility.FinalizeCartAsync(prepared, token);
            return new(verifiedScope with { Decisions = [] }, [], RequestStatus:
                prepared.Cart.Version != expectedCartVersion ? "COMPOSITION_CART_VERSION_CHANGED" : selectionError);
        }
        if (prepared.CompositionSelectionUnproved)
            return new(await eligibility.FinalizeCartAsync(prepared, token), [], RequestStatus: "COMPOSITION_SELECTION_UNPROVED");
        if (invalidChoice)
            return new(await eligibility.FinalizeCartAsync(prepared, token), [], CampaignRewardGiftChoiceStatus.InvalidChoice);
        if (prepared.RewardResourceLimited)
        {
            var limitedPreview = await eligibility.FinalizeCartAsync(prepared, token);
            return new(limitedPreview, [], ResolveChoiceRequestStatus(request, [], true, false),
                CampaignRewardResourceLimitException.Code);
        }
        IReadOnlyDictionary<Guid, RewardSnapshotRead> snapshots = new Dictionary<Guid, RewardSnapshotRead>();
        RewardFactRead facts = new(new Dictionary<Guid, CampaignRewardCandidateFacts>());
        IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof>> setPriceProofs =
            new Dictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof>>();
        IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof>> bundleProofs =
            new Dictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof>>();
        var staleOwners = new HashSet<Guid>();
        var goods = new Dictionary<Guid, IReadOnlyList<CampaignRewardGoodsProposal>>();
        var tiers = new Dictionary<Guid, IReadOnlyList<CampaignRewardTierProposal>>();
        var setPrices = new Dictionary<Guid, IReadOnlyList<CampaignRewardSetPriceProposal>>();
        var economicBundles = new Dictionary<Guid, IReadOnlyList<CampaignRewardEconomicBundleProposal>>();
        var gifts = new Dictionary<Guid, IReadOnlyList<CampaignRewardGiftProposal>>();
        var choices = new Dictionary<Guid, IReadOnlyList<CampaignRewardGiftChoiceProposal>>();
        var shipping = new Dictionary<Guid, IReadOnlyList<CampaignRewardShippingProposal>>();
        var credits = new Dictionary<Guid, IReadOnlyList<CampaignRewardCreditProposal>>();
        var loyalty = new Dictionary<Guid, IReadOnlyList<CampaignRewardLoyaltyProposal>>();
        var limits = new Dictionary<Guid, CampaignRewardLimitProposal>();
        var costs = new Dictionary<Guid, IReadOnlyList<CampaignRewardCostProposal>>();
        bool choiceTargetSeen = false;
        var limited = false;
        try
        {
            foreach (var batch in prepared.Batches)
                foreach (var decision in batch.Decisions)
                {
                    token.ThrowIfCancellationRequested();
                    if (decision.Eligible == true) budget.ChargeWork(1L + decision.Purchases.Count);
                }
            eligibility.RequirePreparedScope(prepared, token);
            snapshots = await rewards.ReadAsync(prepared, budget, token);
            eligibility.RequirePreparedScope(prepared, token);
            choiceTargetSeen = request is not null && snapshots.Values.Any(s =>
                CampaignRewardGiftPolicy.MatchesChoiceTarget(s.Terms, request));
            if (request is not null)
            {
                var rowId = request.Selections.SingleOrDefault()?.RowId;
                snapshots = snapshots.Where(p => CampaignRewardGiftPolicy.MatchesChoiceTarget(p.Value.Terms, request)
                    && (rowId is null || p.Value.Terms.Document.Benefits.Any(b => b.BenefitId == request.BenefitId
                        && b.GiftItems.Any(g => g.RowId == rowId)))).ToDictionary(p => p.Key, p => p.Value);
                choiceTargetSeen = snapshots.Count > 0;
            }
            facts = await factsReader.ReadAsync(prepared, snapshots, budget, token,
                () => eligibility.RequirePreparedScope(prepared, token), request, fullChoices, prepareEmptyQuoteBasis);
            eligibility.RequirePreparedScope(prepared, token);
            setPriceProofs = request is not null || setPriceProofReader is null
                ? new Dictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof>>()
                : await setPriceProofReader.ReadAsync(prepared, snapshots, facts.Candidates, budget, token);
            eligibility.RequirePreparedScope(prepared, token);
            bundleProofs = request is not null || economicBundleProofReader is null
                ? new Dictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof>>()
                : await economicBundleProofReader.ReadAsync(prepared, snapshots, facts, budget, token);
            eligibility.RequirePreparedScope(prepared, token);
            // All owner reads are batched above. ChargeWorkBudget already covers benefit ×
            // matched-line relations; every candidate uses its independent approved baseline.
            foreach (var batch in prepared.Batches)
                foreach (var decision in batch.Decisions)
                {
                    token.ThrowIfCancellationRequested();
                    if (!CampaignRewardSnapshotReader.IsRewardCandidate(decision)
                        || !snapshots.TryGetValue(decision.RevisionId, out var snapshot)
                        || !facts.Candidates.TryGetValue(decision.RevisionId, out var ownerFacts)) continue;
                    var terms = snapshot.Terms;
                    if (terms.Document.Currency != batch.Currency || terms.SellerPartyId != decision.CampaignSellerId
                        || terms.CampaignId != decision.CampaignId || terms.PromotionId != decision.PromotionId
                        || terms.PromotionVersionId != decision.VersionId || terms.RuleVersion != decision.RuleVersion
                        || terms.TermsFingerprint != decision.TermsFingerprint) continue;
                    if (request is not null)
                    {
                        choices.Add(decision.RevisionId, CampaignRewardGiftPolicy.CalculateChoices(terms, ownerFacts,
                            decision.Lines, prepared.Context.Edition.Edition == ToobaEdition.Marketplace,
                            prepared.Cart.Market, (int)prepared.Cart.Channel, request));
                        continue;
                    }
                    goods.Add(decision.RevisionId, CampaignRewardGoodsPolicy.CalculateIndependent(
                        terms.Document.Benefits, ownerFacts.PaidMoneyBasis, decision.Lines, terms.SellerPartyId));
                    tiers.Add(decision.RevisionId, facts.Tiers?.GetValueOrDefault(decision.RevisionId) ?? []);
                    setPrices.Add(decision.RevisionId, CampaignRewardSetPriceScopedPolicy.CalculateIndependent(
                        terms.Document.Benefits, ownerFacts.PaidMoneyBasis, decision.Lines, terms.SellerPartyId,
                        prepared.Cart.Market, batch.Currency, setPriceProofs.GetValueOrDefault(decision.RevisionId)
                            ?? new Dictionary<Guid, CampaignRewardSetPriceMatrixProof>()));
                    economicBundles.Add(decision.RevisionId, CampaignRewardEconomicBundlePolicy.CalculateIndependent(
                        terms.Document.Benefits, ownerFacts.PaidMoneyBasis, decision.Lines, terms.SellerPartyId,
                        prepared.Cart.Market, batch.Currency, bundleProofs.GetValueOrDefault(decision.RevisionId)
                            ?? new Dictionary<Guid, CampaignRewardEconomicBundleProof>()));
                    gifts.Add(decision.RevisionId, CampaignRewardGiftPolicy.CalculateIndependent(terms, ownerFacts,
                        decision.Lines, tiers[decision.RevisionId], prepared.Context.Edition.Edition == ToobaEdition.Marketplace,
                        prepared.Cart.Market, (int)prepared.Cart.Channel));
                    // Full V2 preserves all candidates and benefit families, applying only the
                    // exact per-benefit choice. S13 normal/targeted entry points stay separate.
                    var choice = fullChoices is null
                        ? CampaignRewardGiftPolicy.CalculateChoices(terms, ownerFacts, decision.Lines,
                            prepared.Context.Edition.Edition == ToobaEdition.Marketplace,
                            prepared.Cart.Market, (int)prepared.Cart.Channel)
                        : CampaignRewardGiftPolicy.CalculateFullChoices(terms, ownerFacts, decision.Lines,
                            prepared.Context.Edition.Edition == ToobaEdition.Marketplace,
                            prepared.Cart.Market, (int)prepared.Cart.Channel, fullChoices.ForRevision(terms.RevisionId));
                    choices.Add(decision.RevisionId, choice);
                    var stamp = new CampaignRewardScopeStamp(prepared.Cart.CartId, prepared.Cart.Version,
                        terms.CampaignId, terms.RevisionId, terms.TermsFingerprint, batch.Currency, terms.CurrencyScale,
                        Array.AsReadOnly(decision.Lines.Order().ToArray()));
                    // Order's existing selection reader has identities only, not a final
                    // attributed group charge. Do not call a quote generator or invent a fee.
                    shipping.Add(decision.RevisionId, CampaignRewardShippingPolicy.CalculateIndependent(
                        terms, stamp, ownerFacts.CurrencyScale, prepared.At, null, null));
                    // S13 preview has no accepted selected plan: no gross-basis/preview
                    // credit calculation, even if direct goods proposals are present.
                    credits.Add(decision.RevisionId, CampaignRewardCreditPolicy.PrepareIndependent(
                        terms, stamp, ownerFacts.CurrencyScale, ownerFacts.PaidMoneyBasis));
                    // Points are a separate, unvalued dimension; S13 has no accepted
                    // selected net merchandise plan or admitted Loyalty program.
                    loyalty.Add(decision.RevisionId, CampaignRewardLoyaltyPolicy.PrepareIndependent(
                        terms, stamp, ownerFacts.CurrencyScale, ownerFacts.PaidMoneyBasis));
                    // Bound provisional seller × allocation work before building the
                    // independent cost vector. No extra owner lookups or balance reads.
                    var benefitsCount = terms.Document.Benefits.Count;
                    var allocationCount = terms.Document.FundingPlans.Select(p => p.Allocations.Count).DefaultIfEmpty(0).Max();
                    // Producer and final canonical funding reconciliation both use this request budget.
                    budget.ChargeProduct(2L * allocationCount, (long)benefitsCount * Math.Max(1, decision.Purchases.Count)
                        + terms.Gifts.Count);
                    budget.ChargeProduct(2L * benefitsCount, (long)benefitsCount + terms.Gifts.Count
                        + (terms.Document.Limits?.FunderLimits.Count ?? 0) + (ownerFacts.EligiblePartnerIds?.Count ?? 0));
                    var limit = CampaignRewardLimitPolicy.Prepare(terms, stamp);
                    limits.Add(decision.RevisionId, limit);
                    costs.Add(decision.RevisionId, CampaignRewardCostPolicy.ProjectIndependent(terms, stamp, ownerFacts,
                        prepared.Context.Edition.Edition == ToobaEdition.Marketplace, limit,
                        new(goods[decision.RevisionId], tiers[decision.RevisionId], setPrices[decision.RevisionId],
                            economicBundles[decision.RevisionId], gifts[decision.RevisionId], choices[decision.RevisionId],
                            shipping[decision.RevisionId], credits[decision.RevisionId], loyalty[decision.RevisionId])));
                }
            eligibility.RequirePreparedScope(prepared, token);
            staleOwners.UnionWith(await factsReader.VerifyPartnersAsync(facts, token,
                () => eligibility.RequirePreparedScope(prepared, token)));
            eligibility.RequirePreparedScope(prepared, token);
        }
        catch (CampaignRewardResourceLimitException)
        {
            limited = true;
            // No subset of reward terms/facts is returned. S12 still receives its normal final fence.
            snapshots = new Dictionary<Guid, RewardSnapshotRead>();
            goods.Clear();
            tiers.Clear();
            setPrices.Clear();
            economicBundles.Clear();
            gifts.Clear();
            choices.Clear();
            shipping.Clear();
            credits.Clear();
            loyalty.Clear();
            limits.Clear();
            costs.Clear();
        }
        eligibility.RequirePreparedScope(prepared, token);
        Func<CancellationToken, Task>? verifyGiftBindings = snapshots.Count > 0 && facts.GiftRead is not null
            ? async ct =>
            {
                try { staleOwners.UnionWith(await factsReader.VerifyGiftAsync(prepared, facts, budget, ct,
                    () => eligibility.RequirePreparedScope(prepared, ct))); }
                catch (CampaignRewardResourceLimitException) { limited = true; /* Discard every reward below. */ }
            }
            : null;
        var hashes = snapshots.ToDictionary(x => x.Key, x => x.Value.PayloadHash);
        CampaignCompositionEvidence? composition = null;
        CampaignCartEligibilityPreview verified;
        if (fullChoices is not null)
        {
            var finalized = await eligibility.FinalizeCompositionCartAsync(prepared, token, hashes, verifyGiftBindings, budget);
            verified = finalized.Preview;
            composition = finalized.Evidence;
            limited |= finalized.ResourceLimited;
            if (limited)
                return new(verified with { Decisions = [] }, [], RequestStatus: CampaignRewardResourceLimitException.Code);
        }
        else verified = await eligibility.FinalizeCartAsync(prepared, token, hashes, verifyGiftBindings);
        eligibility.RequirePreparedScope(prepared, token);
        var candidates = verified.Decisions.Select(d =>
        {
            token.ThrowIfCancellationRequested();
            if (d.Eligible != true) return new CampaignRewardCandidatePreparation(d,
                d.Eligible == false ? "NOT_ELIGIBLE" : d.Reason, null, null);
            if (limited) return new CampaignRewardCandidatePreparation(d, CampaignRewardResourceLimitException.Code, null, null);
            if (!snapshots.TryGetValue(d.RevisionId, out var read)
                || read.Terms.PromotionId != d.PromotionId || read.Terms.PromotionVersionId != d.VersionId
                || read.Terms.RuleVersion != d.RuleVersion || read.Terms.TermsFingerprint != d.TermsFingerprint
                || read.Terms.CampaignId != d.CampaignId || read.Terms.Document.Currency != d.Currency)
                return new CampaignRewardCandidatePreparation(d, "RECONFIRM_REQUIRED", null, null);
            if (staleOwners.Contains(d.RevisionId))
                return new CampaignRewardCandidatePreparation(d, "STALE_REWARD_OWNER_FACTS", null, null);
            if (!facts.Candidates.TryGetValue(d.RevisionId, out var ownerFacts))
                return new CampaignRewardCandidatePreparation(d, "OWNER_FACTS_UNPROVED", null, null);
            if (request is not null)
            {
                if (!choices.TryGetValue(d.RevisionId, out var targeted) || targeted.Count != 1
                    || !ProposalsMatch(d, read.Terms.CurrencyScale, [], [], choices: targeted)
                    || !ChoiceSelectionMatchesRequest(targeted, request))
                    return new CampaignRewardCandidatePreparation(d, "STALE_REWARD_OWNER_FACTS", null, null);
                ownerFacts = ownerFacts with { ExecutionGates = (ownerFacts.ExecutionGates ?? [])
                    .Concat(targeted.SelectMany(p => p.ExecutionGates)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() };
                return new CampaignRewardCandidatePreparation(d, targeted[0].Reason, read.Terms, read.PayloadHash,
                    ownerFacts, GiftChoiceProposals: targeted);
            }
            if (!goods.TryGetValue(d.RevisionId, out var proposals))
                return new CampaignRewardCandidatePreparation(d, "CASH_PROPOSALS_UNPROVED",
                    read.Terms, read.PayloadHash, ownerFacts);
            if (!tiers.TryGetValue(d.RevisionId, out var tierProposals))
                return new CampaignRewardCandidatePreparation(d, "TIER_PROPOSALS_UNPROVED",
                    read.Terms, read.PayloadHash, ownerFacts);
            if (!setPrices.TryGetValue(d.RevisionId, out var setPriceProposals))
                return new CampaignRewardCandidatePreparation(d, "SETPRICE_PROPOSALS_UNPROVED",
                    read.Terms, read.PayloadHash, ownerFacts);
            if (!economicBundles.TryGetValue(d.RevisionId, out var bundleProposals))
                return new CampaignRewardCandidatePreparation(d, "ECONOMIC_BUNDLE_PROPOSALS_UNPROVED",
                    read.Terms, read.PayloadHash, ownerFacts);
            if (!gifts.TryGetValue(d.RevisionId, out var giftProposals))
                return new CampaignRewardCandidatePreparation(d, "GIFT_PROPOSALS_UNPROVED",
                    read.Terms, read.PayloadHash, ownerFacts);
            if (!choices.TryGetValue(d.RevisionId, out var choiceProposals))
                return new CampaignRewardCandidatePreparation(d, "GIFT_CHOICE_PROPOSALS_UNPROVED",
                    read.Terms, read.PayloadHash, ownerFacts);
            if (!shipping.TryGetValue(d.RevisionId, out var shippingProposals)
                || !credits.TryGetValue(d.RevisionId, out var creditProposals)
                || !loyalty.TryGetValue(d.RevisionId, out var loyaltyProposals))
                return new CampaignRewardCandidatePreparation(d, "DEFERRED_PROPOSALS_UNPROVED",
                    read.Terms, read.PayloadHash, ownerFacts);
            if (!limits.TryGetValue(d.RevisionId, out var limitProposal)
                || !costs.TryGetValue(d.RevisionId, out var costProposals))
                return new CampaignRewardCandidatePreparation(d, "COST_PROPOSALS_UNPROVED",
                    read.Terms, read.PayloadHash, ownerFacts);
            // Bind every calculated proposal to the exact verified S12 paid IDs and currency/scale.
            if (!ProposalsMatch(d, read.Terms.CurrencyScale, proposals, tierProposals, setPriceProposals, bundleProposals, giftProposals, choiceProposals)
                || !(fullChoices?.MatchesCandidate(d.RevisionId, choiceProposals)
                    ?? ChoiceSelectionMatchesRequest(choiceProposals, request))
                || !CampaignRewardDeferredPreviewFence.Matches(verified.CartId, verified.CartVersion, d,
                    read.Terms, shippingProposals, creditProposals, loyaltyProposals)
                || !CampaignRewardCostPreviewFence.Matches(verified.CartId, verified.CartVersion, d,
                    read.Terms, limitProposal, costProposals,
                    prepared.Context.Edition.Edition == ToobaEdition.Marketplace, ownerFacts, giftProposals, choiceProposals))
                return new CampaignRewardCandidatePreparation(d, "STALE_REWARD_OWNER_FACTS", null, null);

            ownerFacts = CampaignRewardExecutionGatePolicy.WithVerifiedProposals(ownerFacts,
                new(proposals, tierProposals, setPriceProposals, bundleProposals, giftProposals, choiceProposals,
                    shippingProposals, creditProposals, loyaltyProposals), limitProposal, costProposals);

            var status = ownerFacts.UnresolvedGates.Count > 0 ? "OWNER_FACTS_BLOCKED"
                : ProposalStatus(proposals, tierProposals, setPriceProposals, bundleProposals, giftProposals,
                    choiceProposals, shippingProposals, creditProposals, loyaltyProposals);
            // Every family/owner gate remains visible. No calculation authorizes a whole
            // campaign; even Calculated is a diagnostic that requires S14 admission.
            return new CampaignRewardCandidatePreparation(d, status,
                read.Terms, read.PayloadHash, ownerFacts, proposals, tierProposals, setPriceProposals, bundleProposals,
                giftProposals, choiceProposals, shippingProposals, creditProposals, loyaltyProposals,
                limitProposal, costProposals);
        }).ToArray();
        eligibility.RequirePreparedScope(prepared, token);
        if (coupon is not null && (candidates.Length != 1 || candidates[0].Eligibility.Eligible != true
            || candidates[0].Eligibility.CampaignId != coupon.CampaignId || candidates[0].Eligibility.RevisionId != coupon.RevisionId
            || candidates[0].Terms is not { HasCoupon: true, Document.Limits.ClaimPolicy: "code" }))
            return new(verified with { Decisions = [] }, [], RequestStatus: "COMPOSITION_COUPON_UNPROVED");
        IReadOnlyList<CheckoutGiftChoiceRequirement>? choiceRequirements = null;
        CampaignCompositionBatchProjection? compositionProjection = null;
        if (fullChoices is not null)
        {
            if (!fullChoices.MatchesBatch(candidates, token))
                return new(verified with { Decisions = [] }, [], RequestStatus: "COMPOSITION_CHOICE_UNAVAILABLE");
            try
            {
                compositionProjection = CampaignCompositionPartitionProjection.Project(prepared, verified, candidates,
                    composition, facts.CurrencyScales, budget, token, facts.OwnerRoundingMode, prepareEmptyQuoteBasis);
                if (compositionProjection is not null)
                    compositionProjection = CampaignCompositionPriceProofProjection.Attach(compositionProjection,
                        candidates, verified.Market, setPriceProofs, bundleProofs, budget, token);
                if (compositionProjection is not null)
                    compositionProjection = CampaignCompositionGiftProofProjection.Attach(compositionProjection,
                        candidates, fullChoices, (int)prepared.Cart.Channel, budget, token);
                if (compositionProjection is null)
                    return new(verified with { Decisions = [] }, [], RequestStatus: "COMPOSITION_INPUT_UNPROVED");
                choiceRequirements = CampaignCompositionChoiceProjection.Project(verified, candidates, budget, token, coupon);
                if (choiceRequirements is null)
                    return new(verified with { Decisions = [] }, [], RequestStatus: "COMPOSITION_REWARD_UNPROVED");
            }
            catch (CampaignRewardResourceLimitException)
            {
                return new(verified with { Decisions = [] }, [], RequestStatus: CampaignRewardResourceLimitException.Code);
            }
            eligibility.RequirePreparedScope(prepared, token);
        }
        if (resolveReference && coupon is not null)
        {
            // A mid-flight revocation, quota exhaustion, policy/subject/scope change
            // must discard the entire targeted batch. No second S12/S13 pass.
            try
            {
                var fresh = await protectedReferences!.ReadAsync(authenticatedUserId!.Value, cartId,
                    expectedCartVersion!.Value, coupon.Reference, budget, token);
                eligibility.RequirePreparedScope(prepared, token);
                if (fresh != coupon)
                    return new(verified with { Decisions = [] }, [], RequestStatus: "COMPOSITION_COUPON_UNPROVED");
            }
            catch (CampaignCompositionBudgetExceededException)
            {
                return new(verified with { Decisions = [] }, [], RequestStatus: CampaignRewardResourceLimitException.Code);
            }
        }
        var choiceStatus = ResolveChoiceRequestStatus(request, candidates, limited, choiceTargetSeen);
        // Invalid/foreign target returns no campaign decision or unrelated candidate.
        if (request is not null && (!choiceTargetSeen || choiceStatus == CampaignRewardGiftChoiceStatus.InvalidChoice))
            return new(verified with { Decisions = [] }, [], choiceStatus,
                limited ? CampaignRewardResourceLimitException.Code : null);
        return new(verified, candidates, choiceStatus, limited ? CampaignRewardResourceLimitException.Code : null,
            composition, choiceRequirements, compositionProjection, resolveReference ? coupon : null);
    }

    internal static bool ProposalsMatch(CampaignCartEligibilityDecision decision, int currencyScale,
        IReadOnlyList<CampaignRewardGoodsProposal> goods, IReadOnlyList<CampaignRewardTierProposal> tiers,
        IReadOnlyList<CampaignRewardSetPriceProposal>? setPrices = null,
        IReadOnlyList<CampaignRewardEconomicBundleProposal>? economicBundles = null,
        IReadOnlyList<CampaignRewardGiftProposal>? gifts = null,
        IReadOnlyList<CampaignRewardGiftChoiceProposal>? choices = null)
    {
        var verifiedIds = decision.LineIds.ToHashSet();
        bool Matches(string currency, int scale, IEnumerable<Guid> lineIds)
        {
            var ids = lineIds.ToArray();
            return currency == decision.Currency && scale == currencyScale && ids.Length == verifiedIds.Count
                && ids.ToHashSet().SetEquals(verifiedIds);
        }
        return verifiedIds.Count == decision.LineIds.Count
            && goods.All(p => p.Calculation is not { } c
                || Matches(c.Currency, c.CurrencyScale, c.Lines.Select(l => l.LineId)))
            && tiers.All(p => p.Calculation is not { } c
                || Matches(c.Currency, c.CurrencyScale, c.Lines.Select(l => l.LineId)))
            && (setPrices ?? []).All(p => p.Calculation is not { } c
                || Matches(c.Currency, c.CurrencyScale, c.Lines.Select(l => l.LineId)))
            && (economicBundles ?? []).All(p => p.Calculation is not { } c
                || Matches(c.Currency, c.CurrencyScale, c.Lines.Select(l => l.LineId)))
            && (gifts ?? []).All(p => p.Calculation is not { } c
                || c.RevisionId == decision.RevisionId && c.TermsFingerprint == decision.TermsFingerprint
                && Matches(c.Currency, c.CurrencyScale, c.MatchedLineIds))
            && (choices ?? []).All(p => p.CampaignId == decision.CampaignId && p.RevisionId == decision.RevisionId
                && p.TermsFingerprint == decision.TermsFingerprint && Matches(p.Currency, p.CurrencyScale, p.MatchedLineIds)
                && ChoiceShapeMatches(p, decision, currencyScale, Matches));
    }

    private static bool ChoiceShapeMatches(CampaignRewardGiftChoiceProposal choice,
        CampaignCartEligibilityDecision decision, int scale, Func<string, int, IEnumerable<Guid>, bool> matches)
    {
        if (choice.Status == CampaignRewardGiftChoiceStatus.ChoiceRequired)
            return choice.Calculation is null && choice.Options.Count is >= 1 and <= 20
                && choice.Options.Select(o => o.Selection.RowId).Distinct().Count() == choice.Options.Count
                && choice.Options.All(o => o.Selection.RowId != Guid.Empty && o.Selection.EffectiveCommitmentId != Guid.Empty);
        if (!Enum.IsDefined(choice.Status) || choice.Options.Count != 0) return false;
        if (choice.Status != CampaignRewardGiftChoiceStatus.Selected)
            return choice.Calculation is null;
        return choice.Calculation is { } c && c.RevisionId == decision.RevisionId
            && c.TermsFingerprint == decision.TermsFingerprint && c.CurrencyScale == scale
            && matches(c.Currency, c.CurrencyScale, c.MatchedLineIds) && c.Repetitions == 1
            && c.Rows.Count == 1 && c.Rows[0].ProposedQuantity == 1m;
    }

    // A selected diagnostic may only be returned for the exact supplied request. In
    // particular, general previews cannot produce any selected result.
    internal static bool ChoiceSelectionMatchesRequest(IReadOnlyList<CampaignRewardGiftChoiceProposal> choices,
        CampaignRewardGiftChoiceRequest? request)
    {
        var selected = choices.Where(c => c.Status == CampaignRewardGiftChoiceStatus.Selected).ToArray();
        if (selected.Length == 0) return true;
        if (selected.Length != 1 || request?.Selections is not { Count: 1 } || request.Selections[0] is not { } s)
            return false;
        var p = selected[0];
        return p.CampaignId == request.CampaignId && p.RevisionId == request.RevisionId
            && p.TermsFingerprint == request.TermsFingerprint && p.BenefitId == request.BenefitId
            && p.Calculation?.Rows is { Count: 1 } rows && rows[0].RowId == s.RowId
            && rows[0].EffectiveCommitmentId == s.EffectiveCommitmentId
            && rows[0].CompositionFingerprint == s.CompositionFingerprint;
    }

    private static bool ValidChoiceRequest(CampaignRewardGiftChoiceRequest request) =>
        request.CampaignId != Guid.Empty && request.RevisionId != Guid.Empty && request.BenefitId != Guid.Empty
        && request.TermsFingerprint is { Length: 64 } && request.TermsFingerprint.All(IsHex)
        && request.Selections is { Count: <= 1 }
        && request.Selections.All(s => s is not null && s.RowId != Guid.Empty && s.EffectiveCommitmentId != Guid.Empty
            && (s.CompositionFingerprint is null || s.CompositionFingerprint.Length == 64 && s.CompositionFingerprint.All(IsHex)));
    private static bool IsHex(char c) => c is >= '0' and <= '9' or >= 'a' and <= 'f';

    internal static CampaignRewardGiftChoiceStatus? ResolveChoiceRequestStatus(CampaignRewardGiftChoiceRequest? request,
        IReadOnlyList<CampaignRewardCandidatePreparation> candidates, bool limited, bool targetSeen)
    {
        if (request is null) return null;
        if (!ValidChoiceRequest(request)) return CampaignRewardGiftChoiceStatus.InvalidChoice;
        if (limited) return CampaignRewardGiftChoiceStatus.Blocked;
        var proposals = candidates.Where(c => c.Eligibility.Eligible == true)
            .SelectMany(c => c.GiftChoiceProposals ?? [])
            .Where(p => p.CampaignId == request.CampaignId && p.RevisionId == request.RevisionId
                && p.TermsFingerprint == request.TermsFingerprint && p.BenefitId == request.BenefitId).ToArray();
        if (proposals.Length == 1 && ChoiceSelectionMatchesRequest(proposals, request)) return proposals[0].Status;
        // Invalid/foreign target exposes no choice list. A previously seen positive
        // target discarded by the final owner/cart fence is simply unavailable.
        return targetSeen ? CampaignRewardGiftChoiceStatus.GiftUnavailable : CampaignRewardGiftChoiceStatus.InvalidChoice;
    }

    internal static string ProposalStatus(IReadOnlyList<CampaignRewardGoodsProposal> goods,
        IReadOnlyList<CampaignRewardTierProposal> tiers, IReadOnlyList<CampaignRewardSetPriceProposal> setPrices,
        IReadOnlyList<CampaignRewardEconomicBundleProposal> bundles, IReadOnlyList<CampaignRewardGiftProposal> gifts,
        IReadOnlyList<CampaignRewardGiftChoiceProposal> choices,
        IReadOnlyList<CampaignRewardShippingProposal> shipping, IReadOnlyList<CampaignRewardCreditProposal> credits,
        IReadOnlyList<CampaignRewardLoyaltyProposal> loyalty)
    {
        if (goods.Count == 0 && tiers.Count == 0 && setPrices.Count == 0 && bundles.Count == 0 && gifts.Count == 0 && choices.Count == 0
            && shipping.Count == 0 && credits.Count == 0 && loyalty.Count == 0) return "PREPARED_NOT_CALCULATED";
        bool blocked = goods.Any(p => p.Status is CampaignRewardGoodsStatus.Blocked or CampaignRewardGoodsStatus.Invalid)
            || tiers.Any(p => p.Status is CampaignRewardGoodsStatus.Blocked or CampaignRewardGoodsStatus.Invalid)
            || setPrices.Any(p => p.Status is CampaignRewardGoodsStatus.Blocked or CampaignRewardGoodsStatus.Invalid)
            || bundles.Any(p => p.Status is CampaignRewardGoodsStatus.Blocked or CampaignRewardGoodsStatus.Invalid)
            || gifts.Any(p => p.Status is CampaignRewardGoodsStatus.Blocked or CampaignRewardGoodsStatus.Invalid)
            || choices.Any(p => p.Status is CampaignRewardGiftChoiceStatus.InvalidChoice
                or CampaignRewardGiftChoiceStatus.GiftUnavailable or CampaignRewardGiftChoiceStatus.Blocked);
        if (shipping.Count > 0 || credits.Count > 0 || loyalty.Count > 0)
        {
            blocked |= shipping.Any(p => p.Status is CampaignRewardDeferredStatus.Blocked or CampaignRewardDeferredStatus.Invalid)
                || credits.Any(p => p.Status is CampaignRewardDeferredStatus.Blocked or CampaignRewardDeferredStatus.Invalid)
                || loyalty.Any(p => p.Status is CampaignRewardDeferredStatus.Blocked or CampaignRewardDeferredStatus.Invalid);
            bool deferredOnly = goods.Count == 0 && tiers.Count == 0 && setPrices.Count == 0
                && bundles.Count == 0 && gifts.Count == 0 && choices.Count == 0;
            bool onlyShipping = deferredOnly && credits.Count == 0 && loyalty.Count == 0;
            bool onlyCredit = deferredOnly && shipping.Count == 0 && loyalty.Count == 0;
            bool onlyLoyalty = deferredOnly && shipping.Count == 0 && credits.Count == 0;
            if (blocked)
                return onlyCredit ? "CREDIT_PROPOSALS_BLOCKED" : onlyShipping ? "SHIPPING_PROPOSALS_BLOCKED"
                    : onlyLoyalty ? "LOYALTY_PROPOSALS_BLOCKED" : "REWARD_PROPOSALS_BLOCKED";
            if (choices.Any(p => p.Status == CampaignRewardGiftChoiceStatus.ChoiceRequired)) return "REWARD_CHOICE_REQUIRED";
            if (credits.Any(p => p.Status == CampaignRewardDeferredStatus.PendingNetBasis)
                || loyalty.Any(p => p.Status == CampaignRewardDeferredStatus.PendingNetBasis))
                return onlyCredit ? "CREDIT_PENDING_NET_BASIS" : onlyLoyalty ? "LOYALTY_PENDING_NET_BASIS"
                    : "REWARD_PENDING_NET_BASIS";
            return "REWARD_PROPOSALS_NOT_ADMITTED";
        }
        if (choices.Count > 0)
        {
            bool choiceOnly = goods.Count == 0 && tiers.Count == 0 && setPrices.Count == 0 && bundles.Count == 0 && gifts.Count == 0;
            if (blocked) return choiceOnly ? "GIFT_CHOICE_PROPOSALS_BLOCKED" : "REWARD_PROPOSALS_BLOCKED";
            if (choices.Any(p => p.Status == CampaignRewardGiftChoiceStatus.ChoiceRequired))
                return choiceOnly ? "GIFT_CHOICE_REQUIRED" : "REWARD_CHOICE_REQUIRED";
            return choiceOnly ? "GIFT_CHOICE_PROPOSALS_NOT_ADMITTED" : "REWARD_PROPOSALS_NOT_ADMITTED";
        }
        if (gifts.Count > 0)
        {
            if (goods.Count == 0 && tiers.Count == 0 && setPrices.Count == 0 && bundles.Count == 0)
                return blocked ? "GIFT_PROPOSALS_BLOCKED" : "GIFT_PROPOSALS_NOT_ADMITTED";
            return blocked ? "REWARD_PROPOSALS_BLOCKED" : "REWARD_PROPOSALS_NOT_ADMITTED";
        }
        if (bundles.Count > 0)
        {
            if (goods.Count == 0 && tiers.Count == 0 && setPrices.Count == 0)
                return blocked ? "ECONOMIC_BUNDLE_PROPOSALS_BLOCKED" : "ECONOMIC_BUNDLE_PROPOSALS_NOT_ADMITTED";
            return blocked ? "REWARD_PROPOSALS_BLOCKED" : "REWARD_PROPOSALS_NOT_ADMITTED";
        }
        if (setPrices.Count > 0)
        {
            if (goods.Count == 0 && tiers.Count == 0)
                return blocked ? "SETPRICE_PROPOSALS_BLOCKED" : "SETPRICE_PROPOSALS_NOT_ADMITTED";
            return blocked ? "REWARD_PROPOSALS_BLOCKED" : "REWARD_PROPOSALS_NOT_ADMITTED";
        }
        if (tiers.Count == 0) return blocked ? "CASH_PROPOSALS_BLOCKED" : "CASH_PROPOSALS_NOT_ADMITTED";
        if (goods.Count == 0) return blocked ? "TIER_PROPOSALS_BLOCKED" : "TIER_PROPOSALS_NOT_ADMITTED";
        return blocked ? "REWARD_PROPOSALS_BLOCKED" : "REWARD_PROPOSALS_NOT_ADMITTED";
    }
}
