using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NodaTime;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Persistence;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Events;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    private sealed record PreparedEconomic(CampaignEconomicPublicationApproval Approval, CampaignEconomicPublicationSeal Seal,
        CampaignRewardSnapshotTerms Terms, DateTimeOffset At, CampaignCapacityDefinitionRow? Definition,
        CampaignEconomicPublicationRow? Publication, bool Open, CommerceContext Context, StoreCommerceContext Store);

    private static ContractOperationException EconomicRejected(bool opening) =>
        new(opening ? PromotionErrorCodes.ActivateRejected : PromotionErrorCodes.CampaignPublish);

    // The original transition already checked authorization, latest revision, document, references,
    // lifecycle and existing S11 blockers. This method adds independent economic checks; no owner I/O
    // occurs after the generation/campaign locks. Without genuine proof this path is not callable.
    private async Task<PreparedEconomic> PrepareEconomicPublicationAsync(CommercialCampaign campaign,
        CampaignContractRevision revision, string next, Guid? actor, CampaignEconomicPublicationApproval approval,
        ICampaignCompositionWorkBudget budget, bool advancing, CancellationToken token)
    {
        bool open = next == CampaignContractLifecycles.Active;
        var now = Canonical(clock.UtcNow);
        var failure = EconomicRejected(open);
        if (next is not (CampaignContractLifecycles.Published or CampaignContractLifecycles.Active)
            || budget is null || economicEvents is null || db.Database.CurrentTransaction is null || !db.Database.IsNpgsql()
            || commerce is null || actor is not Guid actorId || actorId != approval.ActorId || actorId == Guid.Empty
            || approval.Scope is not { IsValid: true } || approval.ExpectedCommercialRevision != campaign.Revision
            || campaign.Revision == long.MaxValue || approval.ResultingCommercialRevision != campaign.Revision + (advancing ? 1L : 0L)
            || approval.CampaignId != campaign.CampaignId || approval.RevisionId != revision.RevisionId
            || revision.CampaignId != campaign.CampaignId || approval.TermsFingerprint != revision.TermsFingerprint
            || revision.SellerPartyId != campaign.SellerPartyId || revision.Market != approval.Scope.Market
            || revision.ConfirmedAt is null || RequiresSellerParticipation(campaign)
            || open && (now < revision.EffectiveFrom || revision.EffectiveTo is { } end && now >= end
                || revision.ParticipationDeadline is { } deadline && now < deadline)) throw failure;
        var context = commerce.Current;
        var store = economicStore?.Current;
        if (context is null || store is null || !CampaignEconomicScopeAuthority.Matches(approval.Scope, context, store)
            || context.Edition.Edition == ToobaEdition.Marketplace && campaign.SellerPartyId is null) throw failure;

        var stored = await db.Set<CampaignRewardSnapshot>().AsNoTracking().SingleOrDefaultAsync(r => r.RevisionId == revision.RevisionId, token);
        var header = await db.Set<EligibilityHeader>().AsNoTracking().SingleOrDefaultAsync(r => r.RevisionId == revision.RevisionId, token);
        var rules = await db.Set<EligibilityRule>().AsNoTracking().Where(r => r.RevisionId == revision.RevisionId).Take(2).ToArrayAsync(token);
        if (stored is null || stored.Payload is null || stored.Payload.Length > CampaignRewardSnapshotCodec.MaxPayloadBytes)
            throw failure;
        budget.ChargePayload(stored.Payload.Length * 4L);
        var terms = CampaignRewardSnapshotCodec.Decode(stored);
        if (terms is null || header is null || header.RuleCount != 1 || rules.Length != 1
            || header.TermsFingerprint != revision.TermsFingerprint || terms.CampaignId != campaign.CampaignId
            || terms.RevisionId != revision.RevisionId || terms.SellerPartyId != campaign.SellerPartyId
            || terms.Document.Currency != revision.Currency || terms.TermsFingerprint != revision.TermsFingerprint
            || stored.PayloadHash != approval.PayloadHash || rules[0].PromotionId != terms.PromotionId
            || rules[0].PromotionVersionId != terms.PromotionVersionId || rules[0].VersionNumber != terms.RuleVersion
            || approval.Definition?.CampaignStart > revision.EffectiveFrom) throw failure;
        var required = new SortedSet<string>(CampaignRewardExecutionGatePolicy.FromTerms(terms,
            context.Edition.Edition == ToobaEdition.Marketplace), StringComparer.Ordinal);
        // The actual checkout reader supplies more exact dynamic proof gates; protect
        // family-specific publication here as well. No invented source verifier.
        budget.ChargeWork(terms.Document.Benefits.Count);
        foreach (var benefit in terms.Document.Benefits)
        {
            token.ThrowIfCancellationRequested();
            if (benefit.Form == CampaignContractRules.Tiered) required.Add("GATE-TIER-QUANTITY-SCOPE-PROOF");
            if (benefit.Family == "set_price") required.Add("GATE-SETPRICE-QUANTITY-SCOPE-PROOF");
            if (benefit.ReceiptMode == "repeating" && terms.Gifts.Count > 0) required.Add("GATE-GIFT-REPEAT-SCOPE-PROOF");
        }
        var seal = CampaignEconomicPublicationPolicy.Seal(approval, terms, stored.PayloadHash, required.ToArray(),
            now, revision.EffectiveTo, budget, token) ?? throw failure;

        if (!ReferenceEquals(context, commerce.Current) || !ReferenceEquals(store, economicStore?.Current)
            || !CampaignEconomicScopeAuthority.Matches(approval.Scope, context, store)) throw failure;

        // Global lock first. NOWAIT is deliberate: legacy serializable maintenance may
        // already hold a campaign lock; never wait in the reverse order.
        var generation = await db.Set<CampaignEconomicGenerationRow>().FromSqlRaw("""
            SELECT * FROM promotion.promotion_generation WHERE id = 1 FOR UPDATE NOWAIT
            """).AsNoTracking().ToArrayAsync(token);
        if (generation.Length != 1 || generation[0].Version != approval.ExpectedGeneration)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        var locked = await db.Set<CommercialCampaign>().FromSqlInterpolated($"""
            SELECT * FROM promotion.commercial_campaigns WHERE campaign_id = {campaign.CampaignId} FOR UPDATE
            """).AsNoTracking().ToArrayAsync(token);
        if (locked.Length != 1 || locked[0].Revision != campaign.Revision || locked[0].SellerPartyId != campaign.SellerPartyId)
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);

        if (await PromotionReconciliationStopStore.IsStoppedAsync(db, seal.ScopeFingerprint, token)
            || await CampaignEconomicPolicyRevocationStore.IsRevokedAsync(db, seal.ScopeFingerprint, approval.Policy.Identity, token))
            throw failure;
        var definition = await db.Set<CampaignCapacityDefinitionRow>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaign.CampaignId, token);
        if (definition is null)
        {
            // Missing row is not proof of no previous commitments. This must be an
            // externally verified opening proof; no balance is initialized here.
            if (string.IsNullOrWhiteSpace(approval.NoPreviousObligationsProofReference)
                || await db.Set<CampaignEconomicPublicationRow>().AnyAsync(x => x.CampaignId == campaign.CampaignId, token))
                throw failure;
        }
        else
        {
            var previous = new CampaignCapacityDefinition(definition.CampaignId, definition.Currency, definition.CurrencyScale,
                definition.CustomerPeriod, (CampaignCapacityCalendar)definition.Calendar, definition.ZoneId,
                definition.ZoneRulesVersion, (DayOfWeek?)definition.WeekStart, definition.CampaignStart);
            if (!CampaignCapacityWindowPolicy.SameDefinition(previous, approval.Definition)
                || definition.DefinitionHash != seal.DefinitionHash || definition.DefinitionVersion != approval.DefinitionVersion
                || definition.ProofReference != approval.DefinitionProofReference) throw failure;
        }

        var publication = await db.Set<CampaignEconomicPublicationRow>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.RevisionId == revision.RevisionId, token);
        if (publication is not null && (publication.CampaignId != campaign.CampaignId
            || publication.PromotionId != terms.PromotionId || publication.PromotionVersionId != terms.PromotionVersionId
            || publication.RuleVersion != terms.RuleVersion || publication.TermsFingerprint != revision.TermsFingerprint
            || publication.PayloadHash != approval.PayloadHash || publication.ScopeFingerprint != seal.ScopeFingerprint
            || !CampaignEconomicScopeAuthority.MatchesStoredScope(publication, approval.Scope)
            || publication.PolicyVersion != approval.Policy.Version || publication.PolicyFingerprint != approval.Policy.Fingerprint
            || publication.CapacityDefinitionHash != seal.DefinitionHash || publication.Combinable != revision.CombinableWithCampaigns
            || publication.Currency != revision.Currency || publication.CurrencyScale != terms.CurrencyScale)) throw failure;
        var ready = new PreparedEconomic(approval, seal, terms, now, definition, publication, open, context, store);
        RequireEconomicScope(ready);
        return ready;
    }

    private void RequireEconomicScope(PreparedEconomic ready)
    {
        if (!ReferenceEquals(ready.Context, commerce?.Current) || !ReferenceEquals(ready.Store, economicStore?.Current)
            || !CampaignEconomicScopeAuthority.Matches(ready.Approval.Scope, ready.Context, ready.Store))
            throw EconomicRejected(ready.Open);
    }

    private async Task ApplyEconomicPublicationAsync(CommercialCampaign campaign, CampaignContractRevision revision,
        PreparedEconomic ready, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        RequireEconomicScope(ready);
        var a = ready.Approval; var seal = ready.Seal; var terms = ready.Terms; var now = ready.At;
        if (campaign.Revision != a.ResultingCommercialRevision || revision.Lifecycle !=
            (ready.Open ? CampaignContractLifecycles.Active : CampaignContractLifecycles.Published)
            || Canonical(clock.UtcNow) >= seal.ValidUntil) throw EconomicRejected(ready.Open);
        // Query after the legacy save: DB statement triggers may have closed an
        // already-open state. Never reuse an earlier tracked epoch.
        var state = await db.Set<CampaignEconomicStateRow>().SingleOrDefaultAsync(x => x.CampaignId == campaign.CampaignId, token);
        if (ready.Publication is not null && state is not null && state.CurrentRevisionId == revision.RevisionId
            && state.CommercialRevision == campaign.Revision && state.AdmissionOpen == ready.Open
            && (!ready.Open || state.AdmissionEvidenceHash == seal.EvidenceHash && state.AdmissionValidUntil == seal.ValidUntil))
        {
            // Never certify a pre-proof epoch by replaying only its hash.
            if (!await db.Set<CampaignEconomicAdmissionProofRow>().AnyAsync(p => p.CampaignId == state.CampaignId
                && p.Epoch == state.Epoch && p.RevisionId == revision.RevisionId
                && p.CommercialRevision == campaign.Revision && p.EvidenceHash == seal.EvidenceHash
                && p.ValidUntil == seal.ValidUntil, token)) throw EconomicRejected(ready.Open);
            return; // exact authorized adoption retry, no new event or state
        }
        await db.Database.ExecuteSqlRawAsync("SELECT promotion.fn_economic_generation_lock()", token);
        if (ready.Definition is null)
        {
            var d = a.Definition;
            db.Add(new CampaignCapacityDefinitionRow
            {
                CampaignId = campaign.CampaignId, Currency = d.Currency, CurrencyScale = d.CurrencyScale,
                CustomerPeriod = d.CustomerPeriod, Calendar = (int)d.Calendar, ZoneId = d.ZoneId, ZoneRulesVersion = d.ZoneRulesVersion,
                WeekStart = (int?)d.WeekStartsOn, CampaignStart = d.CampaignStart, DefinitionVersion = a.DefinitionVersion,
                ProofReference = a.DefinitionProofReference, DefinitionHash = seal.DefinitionHash, CreatedAt = now
            });
        }
        if (ready.Publication is null)
            db.Add(new CampaignEconomicPublicationRow
            {
                RevisionId = revision.RevisionId, CampaignId = campaign.CampaignId, PublicationVersion = 1,
                PublishedCommercialRevision = campaign.Revision, PromotionId = terms.PromotionId,
                PromotionVersionId = terms.PromotionVersionId, RuleVersion = terms.RuleVersion,
                TermsFingerprint = revision.TermsFingerprint, PayloadHash = a.PayloadHash, ScopeFingerprint = seal.ScopeFingerprint,
                DeploymentId = a.Scope.DeploymentId, Edition = a.Scope.Edition.ToString(), TenantId = a.Scope.TenantId,
                StoreId = a.Scope.StoreId, Market = a.Scope.Market,
                PolicyVersion = a.Policy.Version, PolicyFingerprint = a.Policy.Fingerprint,
                CapacityDefinitionHash = seal.DefinitionHash, AdmissionEvidenceHash = seal.EvidenceHash,
                Combinable = revision.CombinableWithCampaigns, Currency = revision.Currency, CurrencyScale = terms.CurrencyScale,
                ActorId = a.ActorId, PublishedAt = now
            });
        if (state is null)
        {
            state = new CampaignEconomicStateRow { CampaignId = campaign.CampaignId, Epoch = 1 };
            db.Add(state);
        }
        else state.Epoch = checked(state.Epoch + 1);
        state.CurrentRevisionId = revision.RevisionId; state.CommercialRevision = campaign.Revision;
        state.AdmissionOpen = ready.Open; state.AdmissionEvidenceHash = ready.Open ? seal.EvidenceHash : null;
        state.AdmissionValidUntil = ready.Open ? seal.ValidUntil : null; state.UpdatedAt = now;
        RequireEconomicScope(ready);
        AppendEconomicProof(state, a, seal, budget);
        AppendEconomicOutbox(state, a, seal, budget, token);
        await db.SaveChangesAsync(token);
        RequireEconomicScope(ready);
    }

    // Explicit authorized adoption of an already-active S11 revision, never migration/backfill.
    // No route or DI handler until the real policy and owner proof producers exist.
    internal async Task AdoptEconomicPublicationAsync(PromotionCampaignScope scope, Guid revisionId, long expectedRevision,
        Guid actorId, CampaignEconomicPublicationApproval approval, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        await guard.EnsureCanMutateAsync(token);
        if (approval is null || budget is null || db.ChangeTracker.HasChanges() || !db.Database.IsNpgsql()
            || db.Database.CurrentTransaction is not null) throw EconomicRejected(true);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
            var campaign = await RequireCampaignAsync(scope, false, token);
            if (campaign.Revision != expectedRevision) throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            var revision = await db.Set<CampaignContractRevision>().AsNoTracking().Where(x => x.CampaignId == campaign.CampaignId)
                .OrderByDescending(x => x.RevisionNumber).FirstOrDefaultAsync(token);
            if (revision is null || revision.RevisionId != revisionId || revision.Lifecycle != CampaignContractLifecycles.Active
                || RequiresSellerParticipation(campaign)) throw EconomicRejected(true);
            var material = await BuildScopeMaterialAsync(campaign.CampaignId, token);
            var document = await ReadDocumentAsync(revision, token, verifyFingerprint: true, verifiedScopeMaterial: material);
            await ValidateFrozenReferencesAsync(revision, document, token);
            await ValidateExternalFactsAsync(document, token);
            if (CampaignContractRules.ActivationBlockers(document).Count > 0) throw EconomicRejected(true);
            var ready = await PrepareEconomicPublicationAsync(campaign, revision, CampaignContractLifecycles.Active,
                actorId, approval, budget, advancing: false, token);
            await ApplyEconomicPublicationAsync(campaign, revision, ready, budget, token);
            RequireEconomicScope(ready);
            await tx.CommitAsync(token);
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.LockNotAvailable } }
            || ex is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.LockNotAvailable })
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally { db.ChangeTracker.Clear(); }
    }

    // Opaque owner references only; no coupon, customer, transport credential, or payload from the client.
    // Serialize only after the canonical seal verified each gate, scope and interval. Preserve every
    // immutable epoch independently from the mutable state and transient outbox delivery.
    private void AppendEconomicProof(CampaignEconomicStateRow state, CampaignEconomicPublicationApproval a,
        CampaignEconomicPublicationSeal seal, ICampaignCompositionWorkBudget budget)
    {
        var payload = JsonSerializer.Serialize(new
        {
            format = 1, a.ActorId, a.AdmissionReference, a.ValidFrom, requestedValidUntil = a.ValidUntil,
            a.Policy.ApprovalReference, policyFrom = a.Policy.EffectiveFrom, policyUntil = a.Policy.EffectiveTo,
            policyVersion = a.Policy.Version, policyFingerprint = a.Policy.Fingerprint,
            a.DefinitionVersion, a.DefinitionProofReference, a.NoPreviousObligationsProofReference,
            seal.ScopeFingerprint, seal.DefinitionHash, a.TermsFingerprint, a.PayloadHash,
            gates = a.Gates.Decisions.OrderBy(g => g.GateId, StringComparer.Ordinal).Select(g => new
            {
                g.GateId, g.ProofReference, g.EffectiveFrom, g.EffectiveTo
            }).ToArray()
        });
        budget.ChargePayload(4L * payload.Length);
        db.Add(new CampaignEconomicAdmissionProofRow
        {
            CampaignId = state.CampaignId, Epoch = state.Epoch, RevisionId = state.CurrentRevisionId!.Value,
            CommercialRevision = state.CommercialRevision, EvidenceHash = seal.EvidenceHash,
            ValidUntil = seal.ValidUntil, RecordedAt = state.UpdatedAt, ProofPayload = payload
        });
    }

    private void AppendEconomicOutbox(CampaignEconomicStateRow state, CampaignEconomicPublicationApproval approval,
        CampaignEconomicPublicationSeal seal, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        using var w = new CampaignCanonicalWriter("tooba.promotion.economic-state-event", budget, token);
        w.Text(seal.ScopeFingerprint); w.Id(state.CampaignId); w.Id(state.CurrentRevisionId); w.Number(state.Epoch);
        var id = Guid.ParseExact(w.Complete()[..32], "N");
        var metadata = new EventMetadata(id, state.UpdatedAt, CampaignEconomicStateChangedIntegrationEvent.EventTypeName,
            null, 1, approval.Scope.TenantId, approval.Scope.DeploymentId, approval.Scope.Edition);
        var evt = new CampaignEconomicStateChangedIntegrationEvent
        {
            Metadata = metadata, CampaignId = state.CampaignId, RevisionId = state.CurrentRevisionId!.Value,
            Epoch = state.Epoch, AdmissionOpen = state.AdmissionOpen
        };
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = id, OccurredAt = Instant.FromDateTimeOffset(state.UpdatedAt), EventType = metadata.EventType,
            Payload = economicEvents!.SerializePayload(evt), Version = 1, TenantId = approval.Scope.TenantId,
            DeploymentId = approval.Scope.DeploymentId, Edition = approval.Scope.Edition.ToString()
        });
    }
}
